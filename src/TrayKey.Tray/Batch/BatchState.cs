// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Batch;

/// <summary>How far the analysis of one file in a folder has got.</summary>
internal enum BatchState
{
    Waiting,
    Analysing,
    Analysed,

    /// <summary>The person cancelled before this file's turn came.</summary>
    Stopped,
}
