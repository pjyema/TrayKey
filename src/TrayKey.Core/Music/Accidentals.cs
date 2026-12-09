// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>How the black keys are written: C♯ or D♭. <see cref="Automatic"/> is the conventional spelling of each key
/// (<see cref="KeyNames"/>); the other two write every black key one way, for a person who reads music that way.</summary>
public enum Accidentals
{
    Automatic,
    Sharps,
    Flats,
}
