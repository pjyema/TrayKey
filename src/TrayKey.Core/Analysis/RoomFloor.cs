// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>Learns what a room sounds like, frequency by frequency, and says whether anything now stands clearly above it. A room's own sound (a fan,
/// air conditioning, hum, hiss, distant traffic) is steady, so for each frequency the smallest power it had over the last few seconds is
/// that frequency's floor, found without being told when anyone plays or speaks (R. Martin's minimum statistics, 2001). Music, which comes and
/// goes and moves from note to note, rises well above that floor at some of its frequencies; steady room sound never does. Pure and not
/// thread-safe: one per session, fed the audio in the order it arrives, and its answer does not depend on how the audio was cut into blocks.
/// </summary>
/// <remarks>
/// A Hann window of about 93 ms, every half window, from 80 Hz to 5 kHz (below the bass of music and above the notes the models read);
/// each frequency's power is smoothed (0.7 of the last, 0.3 of the new) from the mean of the first three windows, its floor is the least of the
/// smoothed power over the last <see cref="MicrophoneLevelOptions.FloorSeconds"/>, kept in eight sub-windows so the oldest drops out a
/// piece at a time, times 1.5 (a minimum of noisy values sits below its mean). A window's <see cref="Share"/> is the part of the band more than
/// <see cref="MicrophoneLevelOptions.AboveFloorDb"/> above its floor; <see cref="IsAbove"/> is the mean share over the last half second reaching
/// <see cref="MicrophoneLevelOptions.MusicShare"/>. It says nothing for its first second: a floor needs a second of the room. Music playing from the
/// start is learnt as part of the floor, and then rises above it as it changes; steady music with no change at all, for longer than the floor
/// lasts, becomes the floor, which an ordinary song never does.
/// </remarks>
public sealed class RoomFloor
{
    /// <summary>The lowest sample rate a floor can be made for: the band it reads reaches 5 kHz. The stage has none at a lower rate.</summary>
    public const int MinimumSampleRate = 8000;

    private const double LowHz = 80;
    private const double HighHz = 5000;
    private const double WindowSeconds = 0.093;
    private const double Smoothing = 0.7;
    private const double FloorBias = 1.5;
    private const double ShareSeconds = 0.5;
    private const double WarmUpSeconds = 1;
    private const int WarmUpWindows = 3;
    private const int SubWindows = 8;

    private readonly RealFft fft;
    private readonly int windowSize;
    private readonly int hop;
    private readonly float[] hann;
    private readonly float[] ring;
    private readonly float[] frame;
    private readonly double[] power;
    private readonly int firstBin;
    private readonly int bins;
    private readonly double[] smoothed;
    private readonly double[] warm;
    private readonly double[] currentMinimum;
    private readonly double[][] pastMinimums = new double[SubWindows][];
    private readonly double[] pastFloor;
    private readonly int windowsPerSubWindow;
    private readonly double ratio;
    private readonly int shareWindows;
    private readonly double[] recentShares;
    private readonly double musicShare;
    private readonly int warmUpWindows;

    private int written;
    private long samplesSeen;
    private int sinceWindow;
    private long windows;
    private int inSubWindow;
    private int pastCount;
    private int nextPast;
    private int nextShare;
    private int sharesKept;
    private double shareSum;

    public RoomFloor(int sampleRate, MicrophoneLevelOptions? options = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, MinimumSampleRate);
        MicrophoneLevelOptions settings = options ?? new MicrophoneLevelOptions();
        windowSize = 1 << (int)Math.Round(Math.Log2(sampleRate * WindowSeconds));
        hop = windowSize / 2;
        fft = new RealFft(windowSize);
        hann = new float[windowSize];
        for (int i = 0; i < windowSize; i++)
        {
            hann[i] = (float)(0.5 - (0.5 * Math.Cos(2 * Math.PI * i / windowSize)));
        }

        ring = new float[windowSize];
        frame = new float[windowSize];
        power = new double[(windowSize / 2) + 1];
        double binHz = (double)sampleRate / windowSize;
        firstBin = (int)Math.Ceiling(LowHz / binHz);
        int lastBin = Math.Min(windowSize / 2, (int)Math.Floor(HighHz / binHz));
        bins = lastBin - firstBin + 1;
        smoothed = new double[bins];
        warm = new double[bins];
        currentMinimum = new double[bins];
        pastFloor = new double[bins];
        Array.Fill(pastFloor, double.MaxValue);
        for (int i = 0; i < SubWindows; i++)
        {
            pastMinimums[i] = new double[bins];
        }

        double windowsPerSecond = (double)sampleRate / hop;
        windowsPerSubWindow = Math.Max(1, (int)Math.Ceiling(settings.FloorSeconds * windowsPerSecond / SubWindows));
        ratio = Math.Pow(10, settings.AboveFloorDb / 10) * FloorBias;
        shareWindows = Math.Max(1, (int)Math.Ceiling(ShareSeconds * windowsPerSecond));
        recentShares = new double[shareWindows];
        musicShare = settings.MusicShare;
        warmUpWindows = Math.Max(WarmUpWindows, (int)Math.Ceiling(WarmUpSeconds * windowsPerSecond));
    }

    /// <summary>The part of the band that stood more than the margin above its floor in the latest window, from 0 to 1.</summary>
    public double Share { get; private set; }

    /// <summary>The mean of <see cref="Share"/> over the last half second.</summary>
    public double MeanShare => sharesKept == 0 ? 0 : shareSum / sharesKept;

    /// <summary>Whether something stands clearly above the room: music, or anything else that is not steady.</summary>
    public bool IsAbove => windows >= warmUpWindows && MeanShare >= musicShare;

    /// <summary>Takes mono samples in the order they arrive. A sample that is not a number counts as silence.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        foreach (float sample in samples)
        {
            ring[written] = float.IsFinite(sample) ? sample : 0;
            written = (written + 1) % windowSize;
            samplesSeen++;
            if (++sinceWindow == hop)
            {
                sinceWindow = 0;
                if (samplesSeen >= windowSize)
                {
                    Analyse();
                }
            }
        }
    }

    private void Analyse()
    {
        int older = windowSize - written;       // the oldest samples are from `written` to the end of the ring, then from its start
        for (int i = 0; i < older; i++)
        {
            frame[i] = ring[written + i] * hann[i];
        }

        for (int i = older; i < windowSize; i++)
        {
            frame[i] = ring[i - older] * hann[i];
        }

        fft.Power(frame, power);
        windows++;

        if (windows <= WarmUpWindows)
        {
            // Smoothing starts from the mean of the first few windows: starting from one would put the room's chance fluctuation into every floor.
            for (int bin = 0; bin < bins; bin++)
            {
                warm[bin] += power[firstBin + bin] + 1e-20;
            }

            if (windows == WarmUpWindows)
            {
                for (int bin = 0; bin < bins; bin++)
                {
                    smoothed[bin] = warm[bin] / WarmUpWindows;
                    currentMinimum[bin] = smoothed[bin];
                }

                inSubWindow = 1;
            }

            return;
        }

        int above = 0;
        for (int bin = 0; bin < bins; bin++)
        {
            smoothed[bin] = (Smoothing * smoothed[bin]) + ((1 - Smoothing) * (power[firstBin + bin] + 1e-20));
            currentMinimum[bin] = inSubWindow == 0 ? smoothed[bin] : Math.Min(currentMinimum[bin], smoothed[bin]);
            if (smoothed[bin] > ratio * Math.Min(currentMinimum[bin], pastFloor[bin]))
            {
                above++;
            }
        }

        Share = (double)above / bins;
        shareSum += Share - (sharesKept == shareWindows ? recentShares[nextShare] : 0);
        recentShares[nextShare] = Share;
        nextShare = (nextShare + 1) % shareWindows;
        sharesKept = Math.Min(sharesKept + 1, shareWindows);

        if (++inSubWindow >= windowsPerSubWindow)
        {
            Array.Copy(currentMinimum, pastMinimums[nextPast], bins);
            nextPast = (nextPast + 1) % SubWindows;
            pastCount = Math.Min(pastCount + 1, SubWindows);
            inSubWindow = 0;
            for (int bin = 0; bin < bins; bin++)
            {
                double least = double.MaxValue;
                for (int past = 0; past < pastCount; past++)
                {
                    least = Math.Min(least, pastMinimums[past][bin]);
                }

                pastFloor[bin] = least;
            }
        }
    }
}
