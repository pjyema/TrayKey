// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Buffers;

/// <summary>Fixed-capacity circular buffer of mono samples: the audio thread writes, an analysis thread snapshots the most recent window. It locks
/// deliberately: the writer runs a few hundred times a second and the reader twice a second, so contention is negligible and a lock is
/// easier to reason about than a ring of atomics.</summary>
public sealed class SampleRingBuffer
{
    private readonly float[] buffer;
    private readonly Lock gate = new();
    private int writePosition;
    private long totalWritten;

    public SampleRingBuffer(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        buffer = new float[capacity];
    }

    /// <summary>Maximum number of samples retained.</summary>
    public int Capacity => buffer.Length;

    /// <summary>Total samples ever written, including those since overwritten.</summary>
    public long TotalWritten
    {
        get
        {
            lock (gate)
            {
                return totalWritten;
            }
        }
    }

    /// <summary>Samples currently available to read, saturating at <see cref="Capacity"/>.</summary>
    public int Available
    {
        get
        {
            lock (gate)
            {
                return (int)Math.Min(totalWritten, buffer.Length);
            }
        }
    }

    /// <summary>Appends samples, overwriting the oldest once full.</summary>
    public void Write(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty)
        {
            return;
        }

        lock (gate)
        {
            // A block larger than the whole buffer would wrap onto itself; only its tail survives.
            if (samples.Length >= buffer.Length)
            {
                samples[^buffer.Length..].CopyTo(buffer);
                writePosition = 0;
                totalWritten += samples.Length;
                return;
            }

            int firstChunk = Math.Min(samples.Length, buffer.Length - writePosition);
            samples[..firstChunk].CopyTo(buffer.AsSpan(writePosition));

            int remaining = samples.Length - firstChunk;
            if (remaining > 0)
            {
                samples[firstChunk..].CopyTo(buffer);
            }

            writePosition = (writePosition + samples.Length) % buffer.Length;
            totalWritten += samples.Length;
        }
    }

    /// <summary>Copies the most recent samples into <paramref name="destination"/>, oldest first, at its start, and returns how many:
    /// <c>min(destination.Length, Available)</c>.</summary>
    public int ReadMostRecent(Span<float> destination)
    {
        if (destination.IsEmpty)
        {
            return 0;
        }

        lock (gate)
        {
            int available = (int)Math.Min(totalWritten, buffer.Length);
            int count = Math.Min(destination.Length, available);
            if (count == 0)
            {
                return 0;
            }

            // The newest sample sits just before writePosition; walk back `count` from there.
            int start = ((writePosition - count) % buffer.Length + buffer.Length) % buffer.Length;
            int firstChunk = Math.Min(count, buffer.Length - start);
            buffer.AsSpan(start, firstChunk).CopyTo(destination);

            int remaining = count - firstChunk;
            if (remaining > 0)
            {
                buffer.AsSpan(0, remaining).CopyTo(destination[firstChunk..]);
            }

            return count;
        }
    }

    /// <summary>Copies the samples after the first <paramref name="skip"/> of the ones held, oldest first, into <paramref name="destination"/> and
    /// returns how many:
    /// <c>min(destination.Length, Available - skip)</c>.</summary>
    public int ReadFromOldest(int skip, Span<float> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        lock (gate)
        {
            int available = (int)Math.Min(totalWritten, buffer.Length);
            int count = Math.Min(destination.Length, available - skip);
            if (count <= 0)
            {
                return 0;
            }

            int oldest = (((writePosition - available) % buffer.Length) + buffer.Length) % buffer.Length;
            int start = (oldest + skip) % buffer.Length;
            int firstChunk = Math.Min(count, buffer.Length - start);
            buffer.AsSpan(start, firstChunk).CopyTo(destination);
            if (count > firstChunk)
            {
                buffer.AsSpan(0, count - firstChunk).CopyTo(destination[firstChunk..]);
            }

            return count;
        }
    }

    /// <summary>Discards everything, on a discontinuity (a device change, a gap in capture), so that analysis never straddles two
    /// unrelated pieces of audio.</summary>
    public void Clear()
    {
        lock (gate)
        {
            Array.Clear(buffer);
            writePosition = 0;
            totalWritten = 0;
        }
    }
}
