// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;

namespace TrayKey.Core.Tracking;

/// <summary>What a media session says about the audio after a delivery gap or a stretch of silence: whether the sound that comes
/// back is the same track carrying on. It decides whether <see cref="ListeningBuffer"/> treats a gap or a silence as a
/// boundary.</summary>
public enum TrackContinuity
{
    /// <summary>No session names the track, so nothing says the sound is the same music: every gap in delivery and every
    /// silence of a second or more is a boundary. The audio is all there is to go on.</summary>
    None,

    /// <summary>A session is paused on the track, so what comes back is that track resuming.</summary>
    Paused,

    /// <summary>A session is playing the track, so a silence is a rest in it, and a new track will be announced: the session,
    /// not the silence, says where a track ends.</summary>
    Playing,
}
