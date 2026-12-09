// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Dsp;

namespace TrayKey.TempoDetection;

/// <summary>Tempo from the periodicity of note onsets: Ellis-style spectral flux, then an autocorrelation read at every multiple of each candidate
/// beat period.</summary>
/// <remarks>
/// Per window: an onset envelope (1024-point frames every 256 samples, folded into 40 mel bands, log-compressed and differenced, with a
/// moving average subtracted so slow swells do not register); its autocorrelation; a salience for each tempo on the grid, the
/// autocorrelation averaged over the first few multiples of its beat period (averaged, not summed: a sum rewards the fastest candidates
/// for fitting more multiples in, which is how double-time errors happen); and a log-Gaussian preference around
/// <see cref="TempoDetectorOptions.PreferredBpm"/> that resolves what the audio leaves ambiguous, such as 87 against 174. Everything is
/// recomputed from the window on each call, a few milliseconds, which keeps the detector stateless so a pause or a track change resets it for free.
/// </remarks>
public sealed class SpectralFluxTempoDetector : ITempoDetector
{
    private const int FftSize = OnsetBands.FftSize;
    private const int HopSize = OnsetBands.HopSize;
    private const int BandCount = OnsetBands.BandCount;
    private const int MaxMultiples = 8;

    /// <summary>Level the window is normalised to before compression, so compression acts the same at any volume.</summary>
    private const float TargetRms = 0.1f;

    private readonly FftProcessor fft = new(FftSize, FftWindowType.Hann);
    private readonly (int FirstBin, float[] Weights, double CentreHz)[] bands;
    private readonly double[] preference = new double[TempoScores.Count];
    private readonly TempoDetectorOptions options;

    public SpectralFluxTempoDetector(int sampleRate = 22050, TempoDetectorOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
        this.options = options ?? new TempoDetectorOptions();

        RequiredSampleRate = sampleRate;
        FramesPerSecond = (double)sampleRate / HopSize;
        bands = OnsetBands.Build(sampleRate);

        for (int i = 0; i < preference.Length; i++)
        {
            double octaves = Math.Log2(TempoScores.BpmAt(i) / this.options.PreferredBpm);
            double z = octaves / this.options.PreferenceWidthOctaves;
            preference[i] = Math.Exp(-0.5 * z * z);
        }
    }

    private float[]? frameScratch;
    private Complex[]? spectrumScratch;
    private double[]? magnitudeScratch;
    private double[]? bandScratchA;
    private double[]? bandScratchB;

    public string Name => "Spectral flux + autocorrelation";

    public int RequiredSampleRate { get; }

    /// <summary>Six seconds: enough for several beats even at slow tempos; shorter windows give an autocorrelation with too few
    /// repetitions to trust.</summary>
    public int MinimumSampleCount => RequiredSampleRate * 6;

    public double FramesPerSecond { get; }

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out TempoScores? scores)
    {
        scores = null;
        if (monoSamples.Length < MinimumSampleCount || SignalLevel.IsSilent(monoSamples))
        {
            return false;
        }

        double[] envelope = OnsetEnvelope(monoSamples);
        double onsetStrength = envelope.Length == 0 ? 0 : envelope.Max();
        if (onsetStrength < options.MinimumOnsetStrength)
        {
            // Nothing ever starts: a sustained tone or pad has a key but no tempo.
            scores = TempoScores.NoPulse(double.NaN, onsetStrength);
            return false;
        }

        int maxLag = envelope.Length / 2;
        double[] autocorrelation = Autocorrelate(envelope, maxLag);
        if (autocorrelation[0] <= 1e-12)
        {
            scores = TempoScores.NoPulse(0, onsetStrength);
            return false;
        }

        var salience = new double[TempoScores.Count];
        double clarity = 0;
        for (int i = 0; i < salience.Length; i++)
        {
            double period = 60.0 * FramesPerSecond / TempoScores.BpmAt(i);
            int multiples = Math.Min(MaxMultiples, (int)(maxLag / period));
            if (multiples < 1)
            {
                continue;
            }

            double sum = 0;
            for (int k = 1; k <= multiples; k++)
            {
                sum += Interpolate(autocorrelation, k * period);
            }

            double periodicity = Math.Max(0, sum / multiples);
            clarity = Math.Max(clarity, periodicity);
            salience[i] = periodicity * preference[i];
        }

        if (clarity < options.MinimumPulseClarity)
        {
            scores = TempoScores.NoPulse(clarity, onsetStrength);
            return false;
        }

        scores = new TempoScores(salience, clarity, onsetStrength);
        return true;
    }

    public double[] OnsetEnvelope(ReadOnlySpan<float> monoSamples)
    {
        int frameCount = ((monoSamples.Length - FftSize) / HopSize) + 1;
        var flux = new double[Math.Max(frameCount, 0)];
        if (frameCount <= 1)
        {
            return flux;
        }

        float rms = SignalLevel.Rms(monoSamples);
        float gain = rms > 0 ? TargetRms / rms : 1f;

        // Scratch kept between analyses (every few seconds): the detector is one per thread, as its FFT already needs.
        float[] frame = frameScratch ??= new float[FftSize];
        Complex[] spectrum = spectrumScratch ??= new Complex[fft.SpectrumLength];
        double[] magnitudes = magnitudeScratch ??= new double[fft.SpectrumLength];
        double[] previous = bandScratchA ??= new double[BandCount];
        double[] current = bandScratchB ??= new double[BandCount];
        Array.Clear(previous);
        Array.Clear(current);

        for (int f = 0; f < frameCount; f++)
        {
            ReadOnlySpan<float> source = monoSamples.Slice(f * HopSize, FftSize);
            for (int i = 0; i < FftSize; i++)
            {
                frame[i] = source[i] * gain;
            }

            fft.RealForward(frame, spectrum);
            SpectralFlux.Magnitudes(spectrum, magnitudes);
            flux[f] = SpectralFlux.Rise(magnitudes, bands, options.Compression, current, previous, hasPrevious: f > 0);
            (previous, current) = (current, previous);
        }

        return SubtractLocalMean(flux, (int)Math.Round(0.5 * FramesPerSecond));
    }

    private static double[] SubtractLocalMean(double[] values, int width)
    {
        var prefix = new double[values.Length + 1];
        for (int i = 0; i < values.Length; i++)
        {
            prefix[i + 1] = prefix[i] + values[i];
        }

        var result = new double[values.Length];
        int half = width / 2;
        for (int i = 0; i < values.Length; i++)
        {
            int from = Math.Max(0, i - half);
            int to = Math.Min(values.Length, i + half + 1);
            double mean = (prefix[to] - prefix[from]) / (to - from);
            result[i] = Math.Max(0, values[i] - mean);
        }

        return result;
    }

    /// <summary>Autocorrelation of the mean-removed envelope, normalised so lag 0 is 1; biased, which gently favours shorter periods. Removing the
    /// mean matters: the envelope is never negative, so a plain autocorrelation has a floor at every lag, and noise or a sustained tone
    /// looked 30-75 % periodic, more than some real drum loops.</summary>
    public static double[] Autocorrelate(double[] envelope, int maxLag)
    {
        double mean = envelope.Average();
        double[] values = [.. envelope.Select(v => v - mean)];

        var result = new double[maxLag + 1];
        for (int lag = 0; lag <= maxLag; lag++)
        {
            double sum = 0;
            for (int t = 0; t + lag < values.Length; t++)
            {
                sum += values[t] * values[t + lag];
            }

            result[lag] = sum;
        }

        double zero = result[0];
        if (zero > 0)
        {
            for (int lag = 0; lag <= maxLag; lag++)
            {
                result[lag] /= zero;
            }
        }

        return result;
    }

    private static double Interpolate(double[] values, double position)
    {
        int index = (int)position;
        if (index >= values.Length - 1)
        {
            return values[^1];
        }

        double fraction = position - index;
        return (values[index] * (1 - fraction)) + (values[index + 1] * fraction);
    }
}
