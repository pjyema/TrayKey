// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Media;

namespace TrayKey.Core.Tracking;

/// <summary>"Now playing" and the last few tracks, each with its key and tempo: what the media sessions say, joined to what the analysis
/// heard.</summary>
/// <remarks>
/// The two streams reach it separately and not quite in order. A reading computed for the old track can be delivered just after a session
/// announces the new one and would give the new track the old one's key, so the test is arithmetic and not sequence: a reading's window
/// (<see cref="ListeningReading.WindowSeconds"/>, the audio since the buffer last started over) cannot hold more audio than has played
/// since the change, so a longer one (plus a little slack) is the old track's and is ignored. Only readings that heard something
/// (<see cref="ListeningState.Listening"/>, or <see cref="ListeningState.Quiet"/>, a rest in the track that shows what was held) count: an
/// idle one repeats the last result, which after a skip is the old track's. A track keeps what it showed longest, as the evaluation scores it
/// (<see cref="DisplayTally"/>): the settled key that was on display for the most time and the typical tempo, so an outro in another key does
/// not make a song that key; until anything is settled the latest provisional one stands. A track skipped before anything was heard is not
/// filed. Held in memory only, on one thread (the UI's): titles are never logged and never leave the machine, and nothing here is locked.
/// </remarks>
public sealed class TrackHistory
{
    /// <summary>How much longer than the time since the change a window may be, for clock and scheduling jitter.</summary>
    private const double SlackSeconds = 1.5;

    /// <summary>The longest time between two readings that counts as display time: a sleep or a stalled loop is not music heard.</summary>
    private const double LongestSpanSeconds = 10;

    private readonly int capacity;
    private readonly TimeProvider clock;
    private readonly List<TrackEntry> recent = [];
    private DisplayTally tally = new();
    private (KeyEstimate? Key, TempoEstimate? Tempo, long At)? shown;
    private KeyEstimate? lastKey;
    private TempoEstimate? lastTempo;
    private long changedAt;

    /// <param name="capacity">How many finished tracks to keep.</param>
    /// <param name="clock">Where time comes from; tests pass a stepped one.</param>
    public TrackHistory(int capacity = 20, TimeProvider? clock = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        this.capacity = capacity;
        this.clock = clock ?? TimeProvider.System;
    }

    /// <summary>The track being played, or <c>null</c> when no session is announcing one.</summary>
    public TrackEntry? Current { get; private set; }

    /// <summary>The finished tracks, newest first.</summary>
    public IReadOnlyList<TrackEntry> Recent => recent;

    /// <summary>A media session announced a track, or (<c>null</c>) stopped announcing any.</summary>
    /// <returns>Whether anything shown changed.</returns>
    public bool TrackChanged(NowPlaying? track)
    {
        if (track == Current?.Track)
        {
            return false;
        }

        if (Current is not null)
        {
            CloseSpan(clock.GetTimestamp());
            Refresh();
        }

        if (Current is { Key: not null } or { Tempo: not null })
        {
            recent.Insert(0, Current);
            if (recent.Count > capacity)
            {
                recent.RemoveRange(capacity, recent.Count - capacity);
            }
        }

        Current = track is null ? null : new TrackEntry(track, null, null);
        tally = new DisplayTally();
        (shown, lastKey, lastTempo) = (null, null, null);
        changedAt = clock.GetTimestamp();
        return true;
    }

    /// <summary>A reading from the analysis: attached to the current track if it is that track's.</summary>
    /// <returns>Whether the current track's key or tempo changed.</returns>
    public bool Observe(ListeningReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (Current is null)
        {
            return false;
        }

        long now = clock.GetTimestamp();
        CloseSpan(now);
        if (reading.State is not (ListeningState.Listening or ListeningState.Quiet))
        {
            return false;
        }

        // Can this window hold only audio played since the track changed?
        if (reading.WindowSeconds > clock.GetElapsedTime(changedAt).TotalSeconds + SlackSeconds)
        {
            return false;
        }

        shown = (reading.Key, reading.Tempo, now);
        tally.Add(reading.Key, reading.Tempo, 0);       // a settled estimate is the track's at once, before any time has passed on it
        lastKey = reading.Key ?? lastKey;
        lastTempo = reading.Tempo ?? lastTempo;
        return Refresh();
    }

    /// <summary>Counts the time the reading on display has been up, to <paramref name="now"/>, and no reading is on display after it.</summary>
    private void CloseSpan(long now)
    {
        if (shown is { } reading)
        {
            double seconds = Math.Min(LongestSpanSeconds, clock.GetElapsedTime(reading.At, now).TotalSeconds);
            tally.Add(reading.Key, reading.Tempo, seconds);
            shown = null;
        }
    }

    /// <summary>Gives the current track what it showed longest, or the latest provisional estimate while nothing is settled.</summary>
    /// <returns>Whether its key or tempo changed.</returns>
    private bool Refresh()
    {
        KeyEstimate? key = tally.Key ?? lastKey;
        TempoEstimate? tempo = tally.Tempo ?? lastTempo;
        if (Current is null || (ReferenceEquals(key, Current.Key) && ReferenceEquals(tempo, Current.Tempo)))
        {
            return false;
        }

        Current = Current with { Key = key, Tempo = tempo };
        return true;
    }
}
