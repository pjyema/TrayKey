// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Music;
using static TrayKey.Core.Song.SegmentFolding;

namespace TrayKey.Core.Song;

/// <summary>Where a song changes key, read from the raw key probabilities of the replay's own readings with no second pass of the model: the
/// likeliest path through the 24 keys when every switch costs something, then the sections too short to be a key of their own folded into
/// their neighbour, and the relative keys real music confuses joined.</summary>
/// <remarks>The setting is the one measured on GiantSteps+ (544 single-key clips) and 28 songs with a known key: 0.022 changes per clip, and 97 % of
/// spliced songs found within 25 s. The measurement is in <c>docs/research/key.md</c>.</remarks>
public static class KeySections
{
    /// <summary>What switching key costs the path, in nats: the evidence of about four readings that say otherwise at 5 nats each.</summary>
    public const double SwitchCost = 20;

    /// <summary>The shortest stretch that counts as a key of its own.</summary>
    public const double ShortestSeconds = 30;

    /// <summary>The least probability a reading's key is given, so one that a detector rules out does not rule it out for good.</summary>
    private const float LeastProbability = 1e-6f;

    /// <summary>The sections of a song of <paramref name="durationSeconds"/>, from <paramref name="readings"/> (those of the replay, which the
    /// song's own key and tempo are read from): none when no reading has a key to go on, and one when the key never changes.</summary>
    public static IReadOnlyList<KeySection> Decode(
        IReadOnlyList<TimedReading> readings, double durationSeconds, double switchCost = SwitchCost, double shortestSeconds = ShortestSeconds)
    {
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentOutOfRangeException.ThrowIfNegative(switchCost);

        List<TimedReading> evidence =
        [
            .. readings
                .Where(timed => timed.Reading.State is ListeningState.Listening or ListeningState.Quiet && timed.Reading.KeyRaw is not null)
                .OrderBy(timed => timed.AtSeconds),
        ];
        if (evidence.Count == 0)
        {
            return [];
        }

        int[] path = LikeliestPath(evidence, switchCost);

        // A section starts when the path reaches its key, the first at 0, and ends where the next starts, the last with the song.
        var pieces = new List<Piece<int>>();
        for (int i = 0; i < path.Length; i++)
        {
            if (i == 0 || path[i] != path[i - 1])
            {
                pieces.Add(new Piece<int>(i == 0 ? 0 : evidence[i].AtSeconds, 0, path[i]));
            }
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            pieces[i] = pieces[i] with { End = i + 1 < pieces.Count ? pieces[i + 1].Start : Math.Max(durationSeconds, pieces[i].Start) };
        }

        FoldShortest(pieces, shortestSeconds);
        JoinRelatives(pieces);
        PlaceBoundaries(pieces, evidence);

        return [.. pieces.Select(piece => new KeySection(piece.Start, piece.End, MusicalKey.FromIndex(piece.Value)))];
    }

    /// <summary>The shortest stretch a boundary keeps on either side when it is moved to where the change was (<see cref="KeyBoundaryFit"/>).
    /// </summary>
    private const double LeastSectionSeconds = 1;

    /// <summary>Moves each boundary from the end of the window that first named the new key to where the readings say the key changed. Which keys
    /// there are, and how many sections, is already decided: only the times move, and never past a neighbouring boundary.</summary>
    private static void PlaceBoundaries(List<Piece<int>> pieces, List<TimedReading> evidence)
    {
        double[] starts = [.. pieces.Select(piece => piece.Start)];
        for (int i = 1; i < pieces.Count; i++)
        {
            double earliest = pieces[i - 1].Start + LeastSectionSeconds;
            double latest = (i + 1 < pieces.Count ? starts[i + 1] : pieces[i].End) - LeastSectionSeconds;
            double placed = KeyBoundaryFit.Place(
                evidence, MusicalKey.FromIndex(pieces[i - 1].Value), MusicalKey.FromIndex(pieces[i].Value), starts[i], earliest, latest);
            pieces[i - 1] = pieces[i - 1] with { End = placed };
            pieces[i] = pieces[i] with { Start = placed };
        }
    }

    /// <summary>The key of the section that holds <paramref name="seconds"/> (a section begins at its start and ends where the next begins), the key
    /// of the nearest one for a time outside them all, or <c>null</c> when there are none: a chord is spelled by the key it starts in.</summary>
    public static MusicalKey? KeyAt(IReadOnlyList<KeySection> sections, double seconds)
    {
        ArgumentNullException.ThrowIfNull(sections);

        KeySection? nearest = null;
        double nearestDistance = double.MaxValue;
        foreach (KeySection section in sections)
        {
            if (seconds >= section.StartSeconds && seconds < section.EndSeconds)
            {
                return section.Key;
            }

            double distance = seconds < section.StartSeconds ? section.StartSeconds - seconds : seconds - section.EndSeconds;
            if (distance < nearestDistance)
            {
                nearest = section;
                nearestDistance = distance;
            }
        }

        return nearest?.Key;
    }

    /// <summary>The Viterbi path: staying in a key costs nothing, going to any other costs <paramref name="switchCost"/>, a reading is worth the
    /// log of the probability it gives the key, and a tie stays.</summary>
    private static int[] LikeliestPath(List<TimedReading> evidence, double switchCost)
    {
        const int Keys = MusicalKey.Count;
        int count = evidence.Count;
        var from = new byte[count * Keys];
        var score = new double[Keys];
        var next = new double[Keys];

        for (int key = 0; key < Keys; key++)
        {
            score[key] = Emission(evidence[0], key);
        }

        for (int t = 1; t < count; t++)
        {
            int best = 0;
            for (int key = 1; key < Keys; key++)
            {
                if (score[key] > score[best])
                {
                    best = key;
                }
            }

            double switched = score[best] - switchCost;
            for (int key = 0; key < Keys; key++)
            {
                bool stays = score[key] >= switched;
                from[(t * Keys) + key] = (byte)(stays ? key : best);
                next[key] = (stays ? score[key] : switched) + Emission(evidence[t], key);
            }

            (score, next) = (next, score);
        }

        int last = 0;
        for (int key = 1; key < Keys; key++)
        {
            if (score[key] > score[last])
            {
                last = key;
            }
        }

        var path = new int[count];
        for (int t = count - 1; t >= 0; t--)
        {
            path[t] = last;
            last = from[(t * Keys) + last];
        }

        return path;
    }

    private static double Emission(TimedReading timed, int key) => Math.Log(Math.Max(timed.Reading.KeyRaw![key], LeastProbability));

    /// <summary>Joins neighbouring sections in relative keys (the same Camelot number) into the longer one's key, then neighbours that are the
    /// same key: real music confuses a key with its relative all the time, and a mixer minds the difference little.</summary>
    private static void JoinRelatives(List<Piece<int>> pieces)
    {
        for (int i = 0; i + 1 < pieces.Count;)
        {
            MusicalKey left = MusicalKey.FromIndex(pieces[i].Value);
            MusicalKey right = MusicalKey.FromIndex(pieces[i + 1].Value);
            if (left.CamelotNumber != right.CamelotNumber)
            {
                i++;
                continue;
            }

            bool rightIsLonger = pieces[i + 1].Length > pieces[i].Length;
            Absorb(pieces, rightIsLonger ? i : i + 1, rightIsLonger ? i + 1 : i);
            JoinEqual(pieces);
            i = 0;
        }
    }
}
