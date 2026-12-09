// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Buffers;

namespace TrayKey.Core.Tracking;

/// <summary>Why <see cref="ListeningBuffer"/> ended one segment and began another.</summary>
public enum SegmentCause
{
    /// <summary>Audio stopped arriving for over a second and then resumed: a pause, a seek, a stopped player.</summary>
    Gap,

    /// <summary>Sound followed over a second of digital silence: a player between tracks, or paused with its stream open.</summary>
    Silence,

    /// <summary>The capture device changed or capture was rebuilt, so the audio is from somewhere else.</summary>
    DeviceChange,

    /// <summary>A media session announced a different track.</summary>
    TrackChange,

    /// <summary>Asked for directly, with no reason given.</summary>
    Requested,
}
