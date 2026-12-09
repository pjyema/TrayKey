// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Analysis;

/// <summary>What <see cref="AnalysisLayout.For"/> is told when the window shows no result: a song being analysed, or one that could not be
/// (<paramref name="Problem"/>). Sizes are what text decides, in device pixels, measured by the window for the column it will stand in
/// (<see cref="AnalysisLayout.ColumnWidth"/>).</summary>
/// <param name="Problem">A plain message and a way to open another file, rather than the stages and <i>Cancel</i>.</param>
/// <param name="Title">The song's name: the column's width and the height of its one or two lines.</param>
/// <param name="Working">The line that says it is working, with the time so far.</param>
/// <param name="Stages">The row of chips, wrapped to the column.</param>
/// <param name="Message">The message of a problem, wrapped to its own width.</param>
/// <param name="Button"><i>Cancel</i>, or <i>Open another file…</i> for a problem.</param>
internal readonly record struct AnalysisLoadingInput(bool Problem, Size Title, Size Working, Size Stages, Size Message, Size Button);
