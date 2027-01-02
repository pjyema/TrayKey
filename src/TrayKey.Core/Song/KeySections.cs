// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Music;
using static TrayKey.Core.Song.SegmentFolding;

namespace TrayKey.Core.Song;

/// <summary>Where a song changes key, read from the raw key probabilities of the replay's own readings and, where the chord network gave them, its
/// own answers for the key of each moment: two kinds of ear that err in different places, each half of the evidence. Two questions, asked apart:
/// whether the song changes key at all, which takes strong evidence over the whole of it, and then where, which takes less at each change. The
/// likeliest path through the 24 keys answers the second, and how much better it explains the readings than the best single key does answers the
/// first, before the shortest stretches are folded away: asked of what is left after that, it scored no better.</summary>
/// <remarks>One dear switch answered both before, and a song that visits other keys for half a minute read as one key. How the numbers were chosen
/// is in <c>docs/research/key.md</c>.</remarks>
public static class KeySections
{
    /// <summary>What switching key costs the path, in nats.</summary>
    public const double SwitchCost = 5;

    /// <summary>How many nats better than the best single key the path, its switches paid, must explain the song for it to change key at
    /// all.</summary>
    public const double ChangeMargin = 20;

    /// <summary>The shortest stretch that counts as a key of its own.</summary>
    public const double ShortestSeconds = 15;

    /// <summary>The least probability a reading's key is given, so one that a detector rules out does not rule it out for good.</summary>
    private const float LeastProbability = 1e-3f;

    private static readonly double LeastLogProbability = Math.Log(LeastProbability);

    /// <summary>The new sound in a reading that counts once: the live loop's own step. Windows overlap, so a reading taken sooner after the last says
    /// less that is new.</summary>
    private const double StepSeconds = 5;

    /// <summary>The sections of a song of <paramref name="durationSeconds"/>, from <paramref name="readings"/> (those of the replay, which the
    /// song's own key and tempo are read from): none when no reading has a key to go on, and one when the key never changes. Where the replay
    /// rested, <paramref name="network"/> is not asked: it names a key for silence too.</summary>
    public static IReadOnlyList<KeySection> Decode(
        IReadOnlyList<TimedReading> readings, double durationSeconds, KeyFrames? network = null, double switchCost = SwitchCost,
        double changeMargin = ChangeMargin, double shortestSeconds = ShortestSeconds)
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

        List<(double From, double To)> rests = Rests(readings);
        network = network?.Without(rests);
        double[] emissions = Emissions(evidence, rests);
        double[] edges = Edges(evidence, durationSeconds);
        if (network is not null)
        {
            AddNetwork(emissions, network, edges);
        }

        (int[] path, double likelihood) = LikeliestPath(emissions, switchCost);
        (int oneKey, double oneKeyLikelihood) = BestSingleKey(emissions);
        if (likelihood - oneKeyLikelihood < changeMargin)
        {
            Array.Fill(path, oneKey);
        }

        // A section starts where the path reaches its key, the first at 0, and ends where the next starts, the last with the song.
        var pieces = new List<Piece<int>>();
        for (int i = 0; i < path.Length; i++)
        {
            if (i == 0 || path[i] != path[i - 1])
            {
                pieces.Add(new Piece<int>(edges[i], 0, path[i]));
            }
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            pieces[i] = pieces[i] with { End = i + 1 < pieces.Count ? pieces[i + 1].Start : edges[^1] };
        }

        FoldShortest(pieces, shortestSeconds);
        PlaceBoundaries(pieces, evidence, network);

        return [.. pieces.Select(piece => new KeySection(piece.Start, piece.End, MusicalKey.FromIndex(piece.Value)))];
    }

    /// <summary>The shortest stretch a boundary keeps on either side when it is moved to where the change was (<see cref="KeyBoundaryFit"/>).
    /// </summary>
    private const double LeastSectionSeconds = 1;

    /// <summary>Moves each boundary from between the two readings where the path changes to where the evidence around it says the key changed. Which
    /// keys there are, and how many sections, is already decided: only the times move, and never past a neighbouring boundary.</summary>
    private static void PlaceBoundaries(List<Piece<int>> pieces, List<TimedReading> evidence, KeyFrames? network)
    {
        double[] starts = [.. pieces.Select(piece => piece.Start)];
        for (int i = 1; i < pieces.Count; i++)
        {
            double earliest = pieces[i - 1].Start + LeastSectionSeconds;
            double latest = (i + 1 < pieces.Count ? starts[i + 1] : pieces[i].End) - LeastSectionSeconds;
            double placed = KeyBoundaryFit.Place(
                evidence, network, MusicalKey.FromIndex(pieces[i - 1].Value), MusicalKey.FromIndex(pieces[i].Value), starts[i], earliest, latest);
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

    /// <summary>When the replay heard nothing: from each reading that says so to the next that does not, or for good.</summary>
    private static List<(double From, double To)> Rests(IReadOnlyList<TimedReading> readings)
    {
        var rests = new List<(double From, double To)>();
        double? since = null;
        foreach (TimedReading timed in readings.OrderBy(timed => timed.AtSeconds))
        {
            if (timed.Reading.State is ListeningState.Idle or ListeningState.Quiet && timed.Reading.KeyRaw is null)
            {
                since ??= timed.AtSeconds;
            }
            else if (since is { } from)
            {
                rests.Add((from, timed.AtSeconds));
                since = null;
            }
        }

        if (since is { } last)
        {
            rests.Add((last, double.PositiveInfinity));
        }

        return rests;
    }

    /// <summary>What each reading is worth for each key: the log of the probability it gives the key, times the sound in it that the reading before
    /// had not heard, a rest between the two being no sound.</summary>
    private static double[] Emissions(List<TimedReading> evidence, List<(double From, double To)> rests)
    {
        var emissions = new double[evidence.Count * MusicalKey.Count];
        double before = 0;
        for (int t = 0; t < evidence.Count; t++)
        {
            double at = evidence[t].AtSeconds;
            double rested = rests.Sum(rest => Math.Max(0, Math.Min(at, rest.To) - Math.Max(before, rest.From)));
            double weight = Math.Min(at - before - rested, evidence[t].Reading.WindowSeconds) / StepSeconds;
            before = at;
            for (int key = 0; key < MusicalKey.Count; key++)
            {
                emissions[(t * MusicalKey.Count) + key] = weight * Math.Log(Math.Max(evidence[t].Reading.KeyRaw![key], LeastProbability));
            }
        }

        return emissions;
    }

    /// <summary>Where the song passes from one reading to the next: halfway between the middles of their windows, since a reading is stamped with its
    /// window's end. The first is the song's start and the last its end.</summary>
    private static double[] Edges(List<TimedReading> evidence, double durationSeconds)
    {
        var edges = new double[evidence.Count + 1];
        for (int t = 1; t < evidence.Count; t++)
        {
            edges[t] = (Middle(evidence[t - 1]) + Middle(evidence[t])) / 2;
        }

        edges[^1] = Math.Max(durationSeconds, edges[^2]);
        return edges;

        static double Middle(TimedReading timed) => timed.AtSeconds - (Math.Min(timed.Reading.WindowSeconds, timed.AtSeconds) / 2);
    }

    /// <summary>Halves what the readings say and adds half of what the chord network says, each reading taking the frames between its edges, so that
    /// every moment of the song counts once.</summary>
    private static void AddNetwork(double[] emissions, KeyFrames network, double[] edges)
    {
        const double Share = 0.5;
        double weight = Share * network.HopSeconds / StepSeconds;
        int frame = 0;
        for (int t = 0; t + 1 < edges.Length; t++)
        {
            Span<double> ofReading = emissions.AsSpan(t * MusicalKey.Count, MusicalKey.Count);
            foreach (ref double value in ofReading)
            {
                value *= 1 - Share;
            }

            for (; frame < network.Count && frame * network.HopSeconds < edges[t + 1]; frame++)
            {
                ReadOnlySpan<float> keys = network.LogProbabilities.AsSpan(frame * MusicalKey.Count, MusicalKey.Count);
                for (int key = 0; key < MusicalKey.Count; key++)
                {
                    ofReading[key] += weight * Math.Max(keys[key], LeastLogProbability);
                }
            }
        }
    }

    /// <summary>The key that explains all the readings best on its own, and how well.</summary>
    private static (int Key, double Likelihood) BestSingleKey(double[] emissions)
    {
        var total = new double[MusicalKey.Count];
        for (int i = 0; i < emissions.Length; i++)
        {
            total[i % MusicalKey.Count] += emissions[i];
        }

        int best = ArgMax(total);
        return (best, total[best]);
    }

    /// <summary>The Viterbi path, and how well it explains the readings: staying in a key costs nothing, going to any other costs
    /// <paramref name="switchCost"/>, and a tie stays.</summary>
    private static (int[] Path, double Likelihood) LikeliestPath(double[] emissions, double switchCost)
    {
        const int Keys = MusicalKey.Count;
        int count = emissions.Length / Keys;
        var from = new byte[count * Keys];
        double[] score = emissions[..Keys];
        var next = new double[Keys];

        for (int t = 1; t < count; t++)
        {
            int best = ArgMax(score);
            double switched = score[best] - switchCost;
            for (int key = 0; key < Keys; key++)
            {
                bool stays = score[key] >= switched;
                from[(t * Keys) + key] = (byte)(stays ? key : best);
                next[key] = (stays ? score[key] : switched) + emissions[(t * Keys) + key];
            }

            (score, next) = (next, score);
        }

        int last = ArgMax(score);
        double likelihood = score[last];
        var path = new int[count];
        for (int t = count - 1; t >= 0; t--)
        {
            path[t] = last;
            last = from[(t * Keys) + last];
        }

        return (path, likelihood);
    }

    /// <summary>The first of the largest.</summary>
    private static int ArgMax(double[] values)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] > values[best])
            {
                best = i;
            }
        }

        return best;
    }
}
