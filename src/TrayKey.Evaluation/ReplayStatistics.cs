// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>What a replay would have looked like to someone watching the display: which key and tempo were
/// shown, for how long, and how soon they settled.</summary>
/// <remarks>
/// Time-weighted rather than reading-weighted, because readings are more frequent while warming
/// up; counting them equally would over-weight the least reliable part of every track.
/// </remarks>
public sealed class ReplayStatistics
{
    private readonly IReadOnlyDictionary<MusicalKey, double> displayedSeconds;

    private ReplayStatistics(
        DisplayTally tally,
        double? firstSettledAtSeconds,
        double durationSeconds,
        IReadOnlyList<SettledKeySpan> settledKeySpans,
        int keyChanges,
        double keyDisplaySeconds)
    {
        KeyChanges = keyChanges;
        KeyDisplaySeconds = keyDisplaySeconds;
        displayedSeconds = tally.KeySeconds;
        FirstSettledAtSeconds = firstSettledAtSeconds;
        DurationSeconds = durationSeconds;
        TypicalBpm = tally.TypicalBpm;
        SettledKeySpans = settledKeySpans;
        SettledSeconds = displayedSeconds.Values.Sum();
        MostDisplayed = tally.MostDisplayed;
    }

    public double DurationSeconds { get; }

    public double SettledSeconds { get; }

    /// <summary>When the key display first settled, or <c>null</c> if it never did.</summary>
    public double? FirstSettledAtSeconds { get; }

    /// <summary>The key shown for longest - what a listener would say "it said".</summary>
    public MusicalKey? MostDisplayed { get; }

    /// <summary>The time-weighted median of the settled tempo display, or <c>null</c> if tempo never
    /// settled. A median, so that a brief octave excursion does not drag it halfway.</summary>
    public double? TypicalBpm { get; }

    /// <summary>Every stretch a settled key was on display, in time order. Calibration needs these rather than
    /// the per-key totals, because it asks how sure the display <i>said</i> it was at each moment.</summary>
    public IReadOnlyList<SettledKeySpan> SettledKeySpans { get; }

    /// <summary>How many times the key on display changed to another one while music played, settled or provisional. A key
    /// that comes back as the same key after a restart is not a change: time with no key on display is skipped, and a
    /// change is counted against the last key that was shown.</summary>
    public int KeyChanges { get; }

    public double KeyDisplaySeconds { get; }

    /// <summary><see cref="KeyChanges"/> per minute of <see cref="KeyDisplaySeconds"/>: how much the display flapped. A steady
    /// song is near zero; a tracker that follows each chord of a slow piece is high. <c>null</c> if no key was ever shown.</summary>
    public double? KeyChangesPerMinute => KeyDisplaySeconds <= 0 ? null : KeyChanges / (KeyDisplaySeconds / 60);

    public KeyEstimate? FinalSettledKey => SettledKeySpans.Count == 0 ? null : SettledKeySpans[^1].Estimate;

    public IEnumerable<(MusicalKey Key, double Seconds)> DisplayedKeys =>
        displayedSeconds.OrderByDescending(entry => entry.Value).Select(entry => (entry.Key, entry.Value));

    public double ShareOfSettledTime(Func<MusicalKey, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return SettledSeconds <= 0
            ? 0
            : displayedSeconds.Where(entry => predicate(entry.Key)).Sum(entry => entry.Value) / SettledSeconds;
    }

    /// <summary>How many times the listening started over after a key had first been shown: the buffer began a new segment in the middle of what
    /// it was following (a silence or a gap it took for the end of the music). A track replayed alone has none; a track a stage gated wrongly
    /// has one for each rest it cut.</summary>
    public static int RestartsAfterTheFirstKey(IReadOnlyList<TimedReading> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);
        return readings.SkipWhile(timed => timed.Reading.Key is null).Count(timed => timed.Reading.StartedNewSegment);
    }

    /// <summary>Summarises a replay, each reading's display taken to hold until the next reading; <paramref name="durationSeconds"/> is
    /// the audio's length.</summary>
    public static ReplayStatistics From(IReadOnlyList<TimedReading> readings, double durationSeconds)
    {
        ArgumentNullException.ThrowIfNull(readings);

        var tally = new DisplayTally();
        var keySpans = new List<SettledKeySpan>();
        double? firstSettled = null;
        int keyChanges = 0;
        double keyDisplaySeconds = 0;
        MusicalKey? lastShown = null;

        for (int i = 0; i < readings.Count; i++)
        {
            TimedReading current = readings[i];
            // A rest in a track a session is playing shows its key, so it is display time like listening.
            if (current.Reading.State is not (ListeningState.Listening or ListeningState.Quiet))
            {
                continue;
            }

            double until = i + 1 < readings.Count ? readings[i + 1].AtSeconds : durationSeconds;
            double span = Math.Max(0, until - current.AtSeconds);

            if (current.Reading.Key is { } shown)
            {
                keyDisplaySeconds += span;
                if (lastShown is { } before && before != shown.Key)
                {
                    keyChanges++;
                }

                lastShown = shown.Key;
            }

            if (current.Reading.Key is { IsSettled: true } key)
            {
                firstSettled ??= current.AtSeconds;
                keySpans.Add(new SettledKeySpan(current.AtSeconds, span, key));
            }

            tally.Add(current.Reading.Key, current.Reading.Tempo, span);
        }

        return new ReplayStatistics(tally, firstSettled, durationSeconds, keySpans, keyChanges, keyDisplaySeconds);
    }
}
