// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Analysis;

/// <summary>What the scroll viewport holds: the modules, which the window's layout pass places. It says how tall they came to, so the viewport
/// knows how far there is to scroll, and has no layout of its own.</summary>
internal sealed class AnalysisModuleHost : Panel
{
    /// <summary>The modules' height, as <see cref="AnalysisLayout"/> worked it out, with the margin under the last.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int ContentHeight { get; set; }

    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(0, proposedSize.Width), ContentHeight);
}
