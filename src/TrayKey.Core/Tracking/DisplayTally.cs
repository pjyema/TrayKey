// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Music;

namespace TrayKey.Core.Tracking;

/// <summary>What was on display for how long: the settled keys and tempos a run of readings showed, each weighted by the time it stayed up. It
/// gives the key shown longest and the typical tempo (the time-weighted median), which is what a listener would say "it said" and what every
/// accuracy figure of the evaluation scores, so the recent-tracks list and the evaluation share this one definition.</summary>
/// <remarks>
/// Only settled estimates count: a provisional one is a guess that has not earned its time. The key with the most seconds wins and a tie goes to the
/// one that was first on display. The tempo is the median of the settled tempos weighted by their seconds, so a brief excursion to another octave
/// does not drag it halfway; with no seconds at all (an estimate was seen and nothing yet had time to pass) the latest settled one stands.
/// An estimate is the latest one that had the winning key or tempo, so its confidence is the freshest. Not thread-safe.
/// </remarks>
public sealed class DisplayTally
{
    private readonly Dictionary<MusicalKey, double> keySeconds = [];
    private readonly List<MusicalKey> firstShown = [];
    private readonly Dictionary<MusicalKey, KeyEstimate> latestKey = [];
    private readonly List<(double Bpm, double Seconds)> tempoSpans = [];
    private readonly Dictionary<double, TempoEstimate> latestTempo = [];
    private TempoEstimate? lastTempo;

    /// <summary>The seconds each settled key was on display.</summary>
    public IReadOnlyDictionary<MusicalKey, double> KeySeconds => keySeconds;

    /// <summary>The key that was on display longest, or <c>null</c> if no settled key was shown.</summary>
    public MusicalKey? MostDisplayed
    {
        get
        {
            MusicalKey? most = null;
            double mostSeconds = double.NegativeInfinity;
            foreach (MusicalKey key in firstShown)
            {
                if (keySeconds[key] > mostSeconds)       // strictly more: on a tie the one that was shown first stays
                {
                    (most, mostSeconds) = (key, keySeconds[key]);
                }
            }

            return most;
        }
    }

    /// <summary>The latest settled estimate of <see cref="MostDisplayed"/>, or <c>null</c>.</summary>
    public KeyEstimate? Key => MostDisplayed is { } key ? latestKey[key] : null;

    /// <summary>The time-weighted median of the settled tempos, or <c>null</c> if tempo never settled or none had any time.</summary>
    public double? TypicalBpm => WeightedMedian(tempoSpans);

    /// <summary>The latest settled tempo at <see cref="TypicalBpm"/>; with no time to weigh them, the latest settled one; <c>null</c> if
    /// none.</summary>
    public TempoEstimate? Tempo
    {
        get
        {
            double? bpm = TypicalBpm;
            return bpm is { } typical ? latestTempo[typical] : lastTempo;
        }
    }

    /// <summary>Adds what was on display for <paramref name="seconds"/> (a negative span counts as none). A key or tempo that is not settled, or
    /// is <c>null</c>, adds nothing.</summary>
    public void Add(KeyEstimate? key, TempoEstimate? tempo, double seconds)
    {
        double span = Math.Max(0, seconds);
        if (key is { IsSettled: true })
        {
            if (!keySeconds.ContainsKey(key.Key))
            {
                firstShown.Add(key.Key);
            }

            keySeconds[key.Key] = keySeconds.GetValueOrDefault(key.Key) + span;
            latestKey[key.Key] = key;
        }

        if (tempo is { IsSettled: true })
        {
            // A tempo that stays up is one span that grows, so a stream under one title does not add entries for as long as it plays.
            if (tempoSpans.Count > 0 && tempoSpans[^1].Bpm == tempo.Bpm)
            {
                tempoSpans[^1] = (tempo.Bpm, tempoSpans[^1].Seconds + span);
            }
            else
            {
                tempoSpans.Add((tempo.Bpm, span));
            }
            latestTempo[tempo.Bpm] = tempo;
            lastTempo = tempo;
        }
    }

    private static double? WeightedMedian(List<(double Value, double Weight)> items)
    {
        double total = items.Sum(item => item.Weight);
        if (total <= 0)
        {
            return null;
        }

        double half = total / 2;
        double running = 0;
        foreach ((double value, double weight) in items.OrderBy(item => item.Value))
        {
            running += weight;
            if (running >= half)
            {
                return value;
            }
        }

        return items.Max(item => item.Value);
    }
}
