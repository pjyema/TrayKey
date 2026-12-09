// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Analysis;

/// <summary>Why the window has no results to show: what it says in place of them, with a way to open another file.</summary>
internal enum AnalysisProblem
{
    /// <summary>The file could not be read: protected, a codec Windows lacks, or a path that is gone.</summary>
    Unreadable,

    /// <summary>The song is longer than the longest that is analysed.</summary>
    TooLong,

    /// <summary>There is nothing to hear in the file.</summary>
    Silent,

    /// <summary>The person stopped the analysis.</summary>
    Stopped,

    /// <summary>The analysis itself failed; the log has the reason.</summary>
    Failed,
}
