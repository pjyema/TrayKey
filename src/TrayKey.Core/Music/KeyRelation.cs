// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>How an estimated key relates to the true one.</summary>
public enum KeyRelation
{
    Same,

    /// <summary>Same mode, tonic a fifth above - e.g. G major for C major.</summary>
    FifthAbove,

    /// <summary>Same mode, tonic a fifth below - e.g. F major for C major.</summary>
    FifthBelow,

    /// <summary>A major key and its relative minor - e.g. A minor for C major.</summary>
    Relative,

    /// <summary>Same tonic, other mode - e.g. C minor for C major.</summary>
    Parallel,

    Other,
}
