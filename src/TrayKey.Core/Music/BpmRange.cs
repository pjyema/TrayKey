// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Music;

/// <summary>The range a displayed tempo is folded into, the way DJ software lets you choose one.</summary>
public enum BpmRange
{
    /// <summary>The detector's own range, 40-240 BPM, with no folding.</summary>
    Auto,

    From60To120,
    From70To140,
    From80To160,
    From90To180,
}
