// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Analysis;

/// <summary>What <see cref="AnalysisLayout.For"/> is told: the window's client size and DPI, and the sizes that text decides (measured by the
/// window from the fonts in force, so none is a constant). A part that is not shown has <see cref="Size.Empty"/>. All in device pixels.</summary>
/// <param name="Client">The window's client area.</param>
/// <param name="Dpi">The DPI the sizes are for.</param>
/// <param name="TitleLineHeight">The title's row: its font's line and a little room, so no descender is cut.</param>
/// <param name="ShowHeader">Whether the key, the BPM and the notes are shown (the song is analysed).</param>
/// <param name="ShowFoot">Whether the foot is shown.</param>
/// <param name="KeyName">The key's name, or the message that replaces it.</param>
/// <param name="Bpm">The BPM in the facts row.</param>
/// <param name="Certainty">How sure, in the facts row.</param>
/// <param name="Length">The song's length, in the facts row.</param>
/// <param name="MixLabel">"Mixes with".</param>
/// <param name="Chips">The keys that mix.</param>
/// <param name="Transport">The player's buttons and position.</param>
/// <param name="Open">The button that opens another file.</param>
/// <param name="Loading">Set when there is no result to show (a song being analysed, or a problem): the window is then one centred column.</param>
/// <param name="ModuleHeights">The height of each module at the width <see cref="AnalysisLayout.ModuleWidth"/> gives it, in order; 0 for one that
/// is not shown. Null when there are none to place.</param>
internal readonly record struct AnalysisLayoutInput(
    Size Client,
    int Dpi,
    int TitleLineHeight,
    bool ShowHeader,
    bool ShowFoot,
    Size KeyName,
    Size Bpm,
    Size Certainty,
    Size Length,
    Size MixLabel,
    Size Chips,
    Size Transport,
    Size Open,
    AnalysisLoadingInput? Loading = null,
    IReadOnlyList<int>? ModuleHeights = null);
