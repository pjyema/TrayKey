// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Dsp;

namespace TrayKey.KeyDetection;

/// <summary>Measures which of the twelve notes are sounding in a block of audio: the front end of <see cref="ChromaTemplateKeyDetector"/> on its
/// own, so the panel's notes view and the model-less key fallback see exactly the same thing.</summary>
/// <remarks>
/// Spectral peaks are picked from long (8,192-sample) FFT frames, long enough to resolve bass notes a few Hz apart; each peak's frequency
/// is refined by parabolic interpolation, one global tuning offset is estimated from all peaks (±50 cents), and each peak is folded with
/// its first few subharmonics (HPCP-style, so a note's harmonics reinforce its own pitch class) into a 12-bin profile. Not thread-safe (it
/// owns an FFT and its buffers): give each thread its own.
/// </remarks>
public sealed class ChromaProfiler : IPitchProfiler
{
    private const int FftSize = 8192;
    private const int HopSize = FftSize / 2;
    private const double MinimumSeconds = 2.0;
    private const double MinPeakFrequencyHz = 40.0;
    private const double MaxPeakFrequencyHz = 5000.0;
    private const double MinFundamentalHz = 25.0;
    private const int MaxHarmonics = 8;
    private const double HpcpWindowSemitones = 1.0;
    private const double PeakThresholdRatio = 0.05;

    /// <summary>The bass band of <see cref="TryMeasure"/>: where a track's lowest notes, and usually its tonic, sound.</summary>
    private const double BassLowHz = 30.0;
    private const double BassHighHz = 250.0;

    private readonly FftProcessor fft = new(FftSize, FftWindowType.Hann);

    public ChromaProfiler(int sampleRate = 22050)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, FftSize);
        RequiredSampleRate = sampleRate;
    }

    public int RequiredSampleRate { get; }

    public int MinimumSampleCount => (int)(RequiredSampleRate * MinimumSeconds);

    public bool TryProfile(ReadOnlySpan<float> monoSamples, out PitchProfile? profile)
    {
        profile = null;
        return TryChroma(monoSamples, out double[] chroma) && PitchProfile.TryCreate(chroma, out profile);
    }

    /// <summary>What <c>--export-features</c> records beside each analysis: the raw chroma, the same measured on the bass alone (30-250 Hz, peaks
    /// relative to the loudest bass peak) and the window's tuning offset in cents; false when the chroma is (silence, no pitch). The
    /// fallback's own band is unchanged: this adds a second search.</summary>
    public bool TryMeasure(ReadOnlySpan<float> monoSamples, out ChromaFeatures? features)
    {
        features = null;
        if (monoSamples.Length < MinimumSampleCount || SignalLevel.IsSilent(monoSamples))
        {
            return false;
        }

        (List<double> frequencies, List<double> magnitudes) = FindPeaks(monoSamples, MinPeakFrequencyHz, MaxPeakFrequencyHz);
        if (frequencies.Count == 0)
        {
            return false;
        }

        double tuning = EstimateTuningOffset(frequencies, magnitudes);
        double[] chroma = BuildChroma(frequencies, magnitudes, tuning);
        if (MeanAndStd(chroma).Std <= 1e-12)
        {
            return false;
        }

        // The bass is folded with the whole window's tuning: its own few peaks estimate it worse.
        (List<double> bassFrequencies, List<double> bassMagnitudes) = FindPeaks(monoSamples, BassLowHz, BassHighHz);
        double[] bass = BuildChroma(bassFrequencies, bassMagnitudes, tuning);
        features = new ChromaFeatures(chroma, bass, tuning * 100);
        return true;
    }

    /// <summary>The raw 12-bin chroma vector (C first), before it is scaled for display; false when the block is too short or silent or has no
    /// pitch content that stands out from a flat vector.</summary>
    internal bool TryChroma(ReadOnlySpan<float> monoSamples, out double[] chroma)
    {
        chroma = [];

        if (monoSamples.Length < MinimumSampleCount || SignalLevel.IsSilent(monoSamples))
        {
            return false;
        }

        (List<double> frequencies, List<double> magnitudes) = FindPeaks(monoSamples, MinPeakFrequencyHz, MaxPeakFrequencyHz);
        if (frequencies.Count == 0)
        {
            return false;
        }

        double tuningOffsetSemitones = EstimateTuningOffset(frequencies, magnitudes);
        double[] built = BuildChroma(frequencies, magnitudes, tuningOffsetSemitones);

        (_, double std) = MeanAndStd(built);
        if (std <= 1e-12)
        {
            // No usable pitch content survived (e.g. noise with no clear peaks): say so rather than
            // handing the correlation step a flat vector it cannot discriminate anything from.
            return false;
        }

        chroma = built;
        return true;
    }

    /// <summary>Spectral peaks between <paramref name="lowHz"/> and <paramref name="highHz"/> across every frame of the window, each as (frequency
    /// in Hz, linear magnitude): at least 5 % of its frame's loudest in the band, refined by parabolic interpolation of the log-magnitude
    /// spectrum so the 2.7 Hz/bin grid is not the limit of pitch accuracy.</summary>
    private (List<double> Frequencies, List<double> Magnitudes) FindPeaks(ReadOnlySpan<float> monoSamples, double lowHz, double highHz)
    {
        double binHz = (double)RequiredSampleRate / FftSize;
        int minBin = Math.Max(1, (int)(lowHz / binHz));
        int maxBin = Math.Min(fft.SpectrumLength - 2, (int)(highHz / binHz));

        var frequencies = new List<double>();
        var magnitudes = new List<double>();
        if (minBin >= maxBin)
        {
            return (frequencies, magnitudes);
        }

        var frame = new float[FftSize];
        var spectrum = new Complex[fft.SpectrumLength];
        var magnitude = new double[fft.SpectrumLength];

        int frameCount = ((monoSamples.Length - FftSize) / HopSize) + 1;
        for (int f = 0; f < frameCount; f++)
        {
            monoSamples.Slice(f * HopSize, FftSize).CopyTo(frame);
            fft.RealForward(frame, spectrum);

            double frameMax = 0;
            for (int bin = minBin; bin <= maxBin; bin++)
            {
                double m = Math.Sqrt((spectrum[bin].X * spectrum[bin].X) + (spectrum[bin].Y * spectrum[bin].Y));
                magnitude[bin] = m;
                frameMax = Math.Max(frameMax, m);
            }

            if (frameMax <= 0)
            {
                continue;
            }

            double threshold = frameMax * PeakThresholdRatio;
            for (int bin = minBin; bin <= maxBin; bin++)
            {
                double m = magnitude[bin];
                if (m < threshold || m <= magnitude[bin - 1] || m <= magnitude[bin + 1])
                {
                    continue;
                }

                double a = Math.Log(magnitude[bin - 1] + double.Epsilon);
                double b = Math.Log(m + double.Epsilon);
                double c = Math.Log(magnitude[bin + 1] + double.Epsilon);
                double denominator = a - (2 * b) + c;
                double offset = Math.Abs(denominator) > 1e-12 ? Math.Clamp(0.5 * (a - c) / denominator, -1, 1) : 0;

                frequencies.Add((bin + offset) * binHz);
                magnitudes.Add(m);
            }
        }

        return (frequencies, magnitudes);
    }

    /// <summary>A single tuning offset for the whole window: a circular (so ±50 cents does not wrap discontinuously) weighted mean of every peak's
    /// deviation from the nearest semitone.</summary>
    private static double EstimateTuningOffset(List<double> frequencies, List<double> magnitudes)
    {
        double sin = 0, cos = 0;
        for (int i = 0; i < frequencies.Count; i++)
        {
            double midi = 69.0 + (12.0 * Math.Log2(frequencies[i] / 440.0));
            double deviation = midi - Math.Round(midi); // in [-0.5, 0.5)
            double angle = deviation * 2 * Math.PI;
            sin += magnitudes[i] * Math.Sin(angle);
            cos += magnitudes[i] * Math.Cos(angle);
        }

        return sin == 0 && cos == 0 ? 0.0 : Math.Atan2(sin, cos) / (2 * Math.PI);
    }

    /// <summary>Folds every peak and its first few subharmonics (weighted 1/h) into a 12-bin pitch-class profile with a raised-cosine window, so a
    /// peak near but not on a bin still counts.</summary>
    private static double[] BuildChroma(List<double> frequencies, List<double> magnitudes, double tuningOffsetSemitones)
    {
        var chroma = new double[12];

        for (int i = 0; i < frequencies.Count; i++)
        {
            for (int harmonic = 1; harmonic <= MaxHarmonics; harmonic++)
            {
                double subFrequency = frequencies[i] / harmonic;
                if (subFrequency < MinFundamentalHz)
                {
                    break;
                }

                double midi = 69.0 + (12.0 * Math.Log2(subFrequency / 440.0)) - tuningOffsetSemitones;
                double pitchClassPosition = ((midi % 12) + 12) % 12;
                double weight = magnitudes[i] / harmonic;

                for (int bin = 0; bin < 12; bin++)
                {
                    double distance = pitchClassPosition - bin;
                    distance -= 12 * Math.Round(distance / 12.0);
                    if (Math.Abs(distance) < HpcpWindowSemitones)
                    {
                        double window = Math.Cos(distance * Math.PI / (2 * HpcpWindowSemitones));
                        chroma[bin] += weight * window * window;
                    }
                }
            }
        }

        return chroma;
    }

    internal static (double Mean, double Std) MeanAndStd(double[] values)
    {
        double mean = values.Average();
        double variance = 0;
        foreach (double value in values)
        {
            variance += (value - mean) * (value - mean);
        }

        return (mean, Math.Sqrt(variance / values.Length));
    }
}
