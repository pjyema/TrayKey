// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2012-2014 Department of Computational Perception, Johannes Kepler University, Linz, Austria
// SPDX-FileCopyrightText: 2012-2014 Austrian Research Institute for Artificial Intelligence (OFAI), Vienna, Austria
// SPDX-License-Identifier: GPL-3.0-or-later AND BSD-2-Clause
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Dsp;

namespace TrayKey.TempoDetection;

/// <summary>The front end of madmom's online beat networks, at 22,050 Hz, a frame at a time as the samples come. Madmom's own is frames of 2,048
/// samples at 44,100 Hz every 441 (100 a second): the window ending at the frame's time, the magnitude of the half spectrum, a logarithmic
/// filterbank (12 bands an octave from 30 Hz to 17 kHz, each of unit area: 81 bands), <c>log10(1 + x)</c>, and the positive rise since the
/// frame before, stacked on it: 162 inputs. Here the frame is 1,024 samples ending where it does, its window the samples of madmom's that
/// fall on the audio's own (the first or the second of every two), the magnitude doubled (half the samples, half the magnitude; the bins
/// stay 21.5 Hz apart), and the bands above the Nyquist frequency are the zeros madmom's front end gives for audio resampled up from
/// 22,050 Hz. <c>tools/models/export-madmom-beats.py</c> holds this to madmom's on such audio.</summary>
/// <remarks>Not thread-safe: one owner feeds it the samples as they come, in order.</remarks>
public sealed class BeatFrontEnd
{
    /// <summary>Samples in a frame at 22,050 Hz.</summary>
    public const int FrameSamples = 1024;

    private const int MadmomFrame = 2048;
    private const int MadmomHop = 441;
    private const float MagnitudeScale = 2f;

    private readonly BeatBand[] bands;
    private readonly FftProcessor fft = new(FrameSamples, FftWindowType.None);
    private readonly float[][] windows = new float[2][];
    private readonly float[] ring = new float[FrameSamples];
    private readonly float[] frame = new float[FrameSamples];
    private readonly Complex[] spectrum;
    private readonly double[] magnitude = new double[FrameSamples / 2];
    private readonly float[] features;
    private readonly double[] previous;
    private int ringNext;
    private long heard;
    private long frameIndex;
    private long nextEnd;

    public BeatFrontEnd(IReadOnlyList<BeatBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        ArgumentOutOfRangeException.ThrowIfZero(bands.Count);
        this.bands = [.. bands];
        foreach (BeatBand band in this.bands)
        {
            if (band.FirstBin < 0 || band.FirstBin + band.Weights.Length > FrameSamples / 2)
            {
                throw new ArgumentException("A band reaches past the half spectrum.", nameof(bands));
            }
        }

        // np.hanning(2048), and the samples of it that fall on the audio's own: offset 0 or 1, every second one.
        for (int offset = 0; offset < 2; offset++)
        {
            windows[offset] = new float[FrameSamples];
            for (int j = 0; j < FrameSamples; j++)
            {
                windows[offset][j] = (float)(0.5 - (0.5 * Math.Cos(2 * Math.PI * ((2 * j) + offset) / (MadmomFrame - 1))));
            }
        }

        spectrum = new Complex[fft.SpectrumLength];
        features = new float[2 * this.bands.Length];
        previous = new double[this.bands.Length];
    }

    /// <summary>Features in a frame: the bands, then each band's rise.</summary>
    public int Inputs => features.Length;

    public long FramesProduced => frameIndex;

    public void Reset()
    {
        Array.Clear(ring);
        Array.Clear(previous);
        ringNext = 0;
        heard = 0;
        frameIndex = 0;
        nextEnd = 0;
    }

    /// <summary>Hears the next samples and calls <paramref name="onFrame"/> with the number and features of each frame they complete, in
    /// order; the features are valid only during the call.</summary>
    public void Add(ReadOnlySpan<float> samples, Action<long, ReadOnlySpan<float>> onFrame)
    {
        ArgumentNullException.ThrowIfNull(onFrame);
        foreach (float sample in samples)
        {
            ring[ringNext] = sample;
            ringNext = (ringNext + 1) % FrameSamples;
            heard++;

            // Frame n ends at sample 441 n / 2 (madmom's reference sample 441 n at twice the rate, on the audio's own, rounded down): it
            // is made when that sample arrives.
            if (heard - 1 == nextEnd)
            {
                MakeFrame();
                onFrame(frameIndex, features);
                frameIndex++;
                nextEnd = ((long)MadmomHop * frameIndex) / 2;
            }
        }
    }

    private void MakeFrame()
    {
        float[] window = windows[frameIndex % 2 == 0 ? 1 : 0];
        for (int j = 0; j < FrameSamples; j++)
        {
            frame[j] = ring[(ringNext + j) % FrameSamples] * window[j];
        }

        fft.RealForward(frame, spectrum);
        const double Scale = FrameSamples * (double)MagnitudeScale;                        // the FFT divides by its size
        for (int bin = 0; bin < magnitude.Length; bin++)
        {
            magnitude[bin] = Scale * Math.Sqrt((spectrum[bin].X * spectrum[bin].X) + (spectrum[bin].Y * spectrum[bin].Y));
        }

        int count = bands.Length;
        for (int b = 0; b < count; b++)
        {
            BeatBand band = bands[b];
            double energy = 0;
            for (int w = 0; w < band.Weights.Length; w++)
            {
                energy += band.Weights[w] * magnitude[band.FirstBin + w];
            }

            double log = Math.Log10(1 + energy);
            features[b] = (float)log;
            features[count + b] = frameIndex == 0 ? 0f : (float)Math.Max(0, log - previous[b]);
            previous[b] = log;
        }
    }
}
