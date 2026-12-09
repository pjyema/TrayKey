// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Analysis;

/// <summary>Where a stage of the analysis is, as <see cref="StageChips"/> shows it.</summary>
internal enum ChipState
{
    Waiting,
    Working,
    Done,
}
