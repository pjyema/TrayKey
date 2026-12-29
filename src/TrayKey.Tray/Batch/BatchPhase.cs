// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Batch;

/// <summary>What the folder window is doing.</summary>
internal enum BatchPhase
{
    Idle,
    Scanning,
    Analysing,
    Writing,
}
