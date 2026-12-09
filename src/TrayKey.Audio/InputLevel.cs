// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;

namespace TrayKey.Audio;

/// <summary>Measures the level of what a microphone delivers, a second at a time (<see cref="LevelReading"/>). Fed on the capture thread and read
/// from another, so both take a lock; a block is 10 ms whatever size the audio arrives in.</summary>
public sealed class InputLevel
{
    private const int BlocksPerSecond = 100;

    private readonly int blockSamples;
    private readonly double[] meanSquares = new double[BlocksPerSecond];
    private readonly double[] peaks = new double[BlocksPerSecond];
    private readonly Lock gate = new();

    private int filled;
    private int next;
    private double sum;
    private double peak;
    private int inBlock;

    public InputLevel(int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, BlocksPerSecond);
        blockSamples = sampleRate / BlocksPerSecond;
    }

    /// <summary>Takes a block of mono samples.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        lock (gate)
        {
            foreach (float sample in samples)
            {
                sum += (double)sample * sample;
                peak = Math.Max(peak, Math.Abs(sample));
                if (++inBlock == blockSamples)
                {
                    meanSquares[next] = sum / blockSamples;
                    peaks[next] = peak;
                    next = (next + 1) % BlocksPerSecond;
                    filled = Math.Min(filled + 1, BlocksPerSecond);
                    (sum, peak, inBlock) = (0, 0, 0);
                }
            }
        }
    }

    /// <summary>The level of the last second heard (less than a second at the start); <see cref="LevelReading.Silence"/> before any block is
    /// complete.</summary>
    public LevelReading Snapshot()
    {
        double[] blocks;
        double energy;
        double loudest;
        lock (gate)
        {
            if (filled == 0)
            {
                return LevelReading.Silence;
            }

            blocks = new double[filled];
            for (int i = 0; i < filled; i++)
            {
                blocks[i] = Db(meanSquares[i], power: true);
            }

            energy = meanSquares.Take(filled).Average();
            loudest = peaks.Take(filled).Max();
        }

        Array.Sort(blocks);
        return new LevelReading(
            Db(energy, power: true), Db(loudest, power: false), Statistics.Percentile(blocks, 0.10), Statistics.Percentile(blocks, 0.90));
    }

    private static double Db(double value, bool power)
    {
        double db = (power ? 10 : 20) * Math.Log10(value);
        return double.IsFinite(db) ? Math.Max(db, LevelReading.FloorDb) : LevelReading.FloorDb;
    }
}
