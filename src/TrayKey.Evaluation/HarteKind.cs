// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>What a chord label says, as far as the app's two chord qualities can tell.</summary>
public enum HarteKind
{
    /// <summary><c>N</c>: no chord sounds.</summary>
    NoChord,

    /// <summary>A chord whose notes up to its fifth are a major triad: C, C:maj7, C:7, C:9, C:maj(9)/5.</summary>
    Major,

    /// <summary>The same for a minor triad.</summary>
    Minor,

    /// <summary>Suspended, diminished, augmented, a power chord, a chord with a note taken out, or <c>X</c>: a reference chord the major-minor
    /// score leaves out.</summary>
    NotScored,
}
