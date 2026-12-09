// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>What the listener is doing right now.</summary>
public enum ListeningState
{
    Idle,

    /// <summary>Music is playing but there is not yet enough of it to analyse.</summary>
    Buffering,

    Listening,

    /// <summary>
    /// A media session says the track is playing but this moment is silent (a rest or a quiet passage): key and tempo are held and nothing is added.
    /// Not <see cref="Idle"/>, which says nothing plays.
    /// </summary>
    Quiet,
}
