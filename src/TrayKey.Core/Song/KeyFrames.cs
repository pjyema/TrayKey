// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Chords;
using TrayKey.Core.Music;

namespace TrayKey.Core.Song;

/// <summary>The key a chord network hears around each moment of a whole song (<see cref="ChordFrames.Keys"/>).</summary>
/// <param name="LogProbabilities">The logarithm of each key's probability, <see cref="MusicalKey.Count"/> values a frame in the order of
/// <see cref="MusicalKey.Index"/>; frame <c>k</c> stands for the moment <c>k</c> hops into the song.</param>
/// <param name="HopSeconds">The time between frames.</param>
public sealed record KeyFrames(float[] LogProbabilities, double HopSeconds)
{
    /// <summary>How many frames there are.</summary>
    public int Count => LogProbabilities.Length / MusicalKey.Count;

    /// <summary>The same frames with those of <paramref name="rests"/> (in seconds) saying nothing: every key alike.</summary>
    internal KeyFrames Without(IReadOnlyList<(double From, double To)> rests)
    {
        if (rests.Count == 0)
        {
            return this;
        }

        float[] heard = [.. LogProbabilities];
        float alike = -MathF.Log(MusicalKey.Count);
        foreach ((double from, double to) in rests)
        {
            int first = (int)Math.Min(Count, Math.Ceiling(from / HopSeconds));
            int end = (int)Math.Min(Count, Math.Ceiling(to / HopSeconds));
            heard.AsSpan(first * MusicalKey.Count, (end - first) * MusicalKey.Count).Fill(alike);
        }

        return this with { LogProbabilities = heard };
    }

    /// <summary>The keys in what <paramref name="detector"/> heard of a song; <c>null</c> when there is no detector, or it only knows
    /// chords.</summary>
    public static KeyFrames? Of(IChordDetector? detector, ChordFrames? heard) =>
        detector is null || heard is null || heard.Keys.Length == 0
            ? null
            : new KeyFrames(heard.Keys, (double)detector.HopSamples / detector.SampleRate);
}
