// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>The outline of a song's audio: the lowest and highest sample of every hundredth of a second, for a window to draw.</summary>
public sealed class Waveform
{
    /// <summary>Buckets for each second of audio: one for every 10 ms.</summary>
    public const int BucketsPerSecond = 100;

    public Waveform(float[] min, float[] max)
    {
        ArgumentNullException.ThrowIfNull(min);
        ArgumentNullException.ThrowIfNull(max);
        if (min.Length != max.Length)
        {
            throw new ArgumentException("There is a lowest and a highest sample for every bucket.", nameof(max));
        }

        Min = min;
        Max = max;
    }

    /// <summary>The lowest sample of each bucket.</summary>
    public float[] Min { get; }

    /// <summary>The highest sample of each bucket.</summary>
    public float[] Max { get; }

    /// <summary>The outline of <paramref name="samples"/> at <paramref name="sampleRate"/>: <c>ceil(seconds * 100)</c> buckets, the last one
    /// holding what is left. A bucket that holds no sample (a rate below 100 Hz) is 0.</summary>
    public static Waveform From(ReadOnlySpan<float> samples, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 1);
        int count = (int)((((long)samples.Length * BucketsPerSecond) + sampleRate - 1) / sampleRate);
        var min = new float[count];
        var max = new float[count];
        for (int bucket = 0; bucket < count; bucket++)
        {
            int start = (int)((long)bucket * sampleRate / BucketsPerSecond);
            int end = bucket == count - 1 ? samples.Length : (int)((long)(bucket + 1) * sampleRate / BucketsPerSecond);
            if (end <= start)
            {
                continue;
            }

            float low = float.MaxValue;
            float high = float.MinValue;
            foreach (float sample in samples[start..end])
            {
                low = Math.Min(low, sample);
                high = Math.Max(high, sample);
            }

            min[bucket] = low;
            max[bucket] = high;
        }

        return new Waveform(min, max);
    }
}
