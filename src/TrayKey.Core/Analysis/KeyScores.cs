// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Music;

namespace TrayKey.Core.Analysis;

/// <summary>
/// A detector's score for every one of the 24 keys, indexed by <see cref="MusicalKey.Index"/>. The whole distribution and not a winner, since the
/// smoothing layer accumulates distributions across analyses and S-KEY's softmax is not a calibrated confidence on its own.
/// </summary>
public sealed class KeyScores
{
    private readonly float[] scores;

    public KeyScores(float[] scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        if (scores.Length != MusicalKey.Count)
        {
            throw new ArgumentException(
                $"Expected {MusicalKey.Count} scores, got {scores.Length}.", nameof(scores));
        }

        this.scores = scores;
    }

    public float this[int index] => scores[index];

    public float this[MusicalKey key] => scores[key.Index];

    public ReadOnlySpan<float> AsSpan() => scores;

    public MusicalKey Best
    {
        get
        {
            int best = 0;
            for (int i = 1; i < scores.Length; i++)
            {
                if (scores[i] > scores[best])
                {
                    best = i;
                }
            }

            return MusicalKey.FromIndex(best);
        }
    }

    /// <summary>The <paramref name="count"/> highest-scoring keys, best first.</summary>
    public IEnumerable<(MusicalKey Key, float Score)> Top(int count) =>
        scores
            .Select((score, index) => (Key: MusicalKey.FromIndex(index), Score: score))
            .OrderByDescending(entry => entry.Score)
            .Take(count);
}
