// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Dsp;

namespace TrayKey.TempoDetection;

/// <summary>The tempo's spectral flux, heard as it comes: <see cref="SpectralFluxTempoDetector.OnsetEnvelope"/>'s frames and bands
/// (<see cref="OnsetBands"/>), one frame at a time, for the peaks that flash the light and for a beat follower. A live stream cannot have
/// the two things the window version takes over audio that has not arrived: the gain, which scales the window to a fixed RMS so the
/// compression acts the same at any volume, is here the RMS of the last six seconds up to the frame's end, and the local mean is the PLP's
/// own, the last 0.107 s.</summary>
/// <remarks>Not thread-safe: one owner feeds it the samples as they come, in order.</remarks>
public sealed class LiveOnsets
{
    private const int FftSize = OnsetBands.FftSize;
    private const int HopSize = OnsetBands.HopSize;
    private const int BandCount = OnsetBands.BandCount;
    private const float TargetRms = 0.1f;
    private const double Compression = SpectralFlux.DefaultCompression;
    private const double GainSeconds = 6.0;
    private const double LocalAverageSeconds = 0.107;

    private readonly FftProcessor fft = new(FftSize, FftWindowType.Hann);
    private readonly (int FirstBin, float[] Weights, double CentreHz)[] bands;
    private readonly float[] block = new float[FftSize];
    private readonly float[] frame = new float[FftSize];
    private readonly Complex[] spectrum;
    private readonly double[] magnitudes;
    private readonly double[] previous = new double[BandCount];
    private readonly double[] current = new double[BandCount];
    private readonly double[] hopEnergies;
    private readonly double[] recentFlux;

    private int inBlock;
    private double hopEnergy;
    private int inHop;
    private int hopCount;
    private int hopNext;
    private double energyInWindow;
    private long frameIndex;
    private int fluxNext;
    private double fluxSum;

    public LiveOnsets(int sampleRate = 22050)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
        FramesPerSecond = (double)sampleRate / HopSize;
        bands = OnsetBands.Build(sampleRate);
        spectrum = new Complex[fft.SpectrumLength];
        magnitudes = new double[fft.SpectrumLength];
        hopEnergies = new double[Math.Max(1, (int)Math.Round(GainSeconds * sampleRate / HopSize))];
        recentFlux = new double[Math.Max(1, (int)Math.Round(LocalAverageSeconds * FramesPerSecond))];
    }

    public double FramesPerSecond { get; }

    public void Reset()
    {
        inBlock = 0;
        hopEnergy = 0;
        inHop = 0;
        hopCount = 0;
        hopNext = 0;
        energyInWindow = 0;
        frameIndex = 0;
        fluxNext = 0;
        fluxSum = 0;
        Array.Clear(hopEnergies);
        Array.Clear(recentFlux);
        Array.Clear(previous);
    }

    public void Add(ReadOnlySpan<float> samples, Action<OnsetFrame> onFrame)
    {
        ArgumentNullException.ThrowIfNull(onFrame);
        foreach (float sample in samples)
        {
            hopEnergy += (double)sample * sample;
            if (++inHop == HopSize)
            {
                PushHop(hopEnergy);
                hopEnergy = 0;
                inHop = 0;
            }

            block[inBlock++] = sample;
            if (inBlock == FftSize)
            {
                onFrame(MakeFrame());
                Array.Copy(block, HopSize, block, 0, FftSize - HopSize);
                inBlock = FftSize - HopSize;
            }
        }
    }

    /// <summary>The sum of squares of the six seconds of hops up to the frame's end is kept by hops: frame <c>n</c> ends where a hop ends.</summary>
    private void PushHop(double energy)
    {
        if (hopCount == hopEnergies.Length)
        {
            energyInWindow -= hopEnergies[hopNext];
        }
        else
        {
            hopCount++;
        }

        hopEnergies[hopNext] = energy;
        energyInWindow += energy;
        hopNext = (hopNext + 1) % hopEnergies.Length;
    }

    private OnsetFrame MakeFrame()
    {
        double rms = Math.Sqrt(Math.Max(0, energyInWindow) / ((double)hopCount * HopSize));
        float gain = rms > 1e-6 ? (float)(TargetRms / rms) : 0f;
        for (int i = 0; i < FftSize; i++)
        {
            frame[i] = block[i] * gain;
        }

        fft.RealForward(frame, spectrum);
        SpectralFlux.Magnitudes(spectrum, magnitudes);
        double rise = SpectralFlux.Rise(magnitudes, bands, Compression, current, previous, hasPrevious: frameIndex > 0);

        Array.Copy(current, previous, BandCount);

        // The mean over the last frames, the frame itself included, divided by the full length (the PLP's own: a start counts the frames
        // it has not had as zeros).
        fluxSum += rise - recentFlux[fluxNext];
        recentFlux[fluxNext] = rise;
        fluxNext = (fluxNext + 1) % recentFlux.Length;
        double onset = Math.Max(0, rise - (fluxSum / recentFlux.Length));

        return new OnsetFrame(frameIndex++, rise, onset);
    }
}
