// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Media;

namespace TrayKey.Core.Tracking;

/// <summary>Decides, from what a media session reports, when a new track has started and so when the analysis must start over.</summary>
/// <remarks>
/// A track has changed when a session is <i>playing</i> a track that is not the one last played. That leaves out what must not reset
/// anything: a seek (the metadata is the same), a pause and resume of the same track, and a player that re-announces unchanged metadata.
/// Metadata that changes while paused counts only
/// once playback starts, so a player that updates the title before it presses play is not read as two changes. It also says how far the
/// audio can be trusted to mark the end of a track (<see cref="Continuity"/>): while a session plays or pauses on the track, a silence or
/// a pause is not its end, because the session will announce the next one. Not thread-safe; <see cref="TrackFollower"/> serialises calls.
/// </remarks>
public sealed class TrackChangeDetector
{
    /// <summary>The track last played, or <c>null</c> when no session has told us anything usable.</summary>
    public NowPlaying? Track { get; private set; }

    /// <summary>What the session says about the sound after a gap or a silence: <see cref="TrackContinuity.None"/> with no
    /// usable session, <see cref="TrackContinuity.Paused"/> while it is paused on <see cref="Track"/> (what follows is
    /// that track resuming), and <see cref="TrackContinuity.Playing"/> while it plays <see cref="Track"/> (a silence is
    /// a rest in it, and a new track will be announced).</summary>
    public TrackContinuity Continuity { get; private set; }

    /// <summary>Folds in the session's state. Returns true when a new track has started.</summary>
    public bool Observe(MediaSessionState? state)
    {
        // A session with no title tells us nothing about which track this is.
        if (state is null || string.IsNullOrWhiteSpace(state.Track.Title))
        {
            Track = null;
            Continuity = TrackContinuity.None;
            return false;
        }

        if (!state.IsPlaying)
        {
            Continuity = Track is not null && Track == state.Track ? TrackContinuity.Paused : TrackContinuity.None;
            return false;
        }

        // Playing a track: once it is the current one, whether it just became so or already was.
        Continuity = TrackContinuity.Playing;
        if (Track == state.Track)
        {
            return false;
        }

        Track = state.Track;
        return true;
    }
}
