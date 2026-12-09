// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Chords;

/// <summary>What a chord is made of. The chord network hears only <see cref="Major"/> and <see cref="Minor"/>; the rest exist so a person who
/// corrects a chord can say what they hear, and no detector ever returns them.</summary>
public enum ChordQuality
{
    Major,
    Minor,
    Seventh,
    MajorSeventh,
    MinorSeventh,
    Sus2,
    Sus4,
    Diminished,
    Augmented,
}
