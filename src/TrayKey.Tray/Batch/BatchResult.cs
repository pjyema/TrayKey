// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio.Tags;
using TrayKey.Core.Song;
using TrayKey.Tray.Analysis;

namespace TrayKey.Tray.Batch;

/// <summary>What the analysis of one file came to.</summary>
/// <param name="Found">The key and BPM, or <c>null</c> when there is a <paramref name="Problem"/>.</param>
/// <param name="Problem">Why there are none, as the song window would say it.</param>
/// <param name="Tags">The key and BPM the file is tagged with already, or <c>null</c> when its tags cannot be read.</param>
internal sealed record BatchResult(SongKeyAndTempo? Found, AnalysisProblem? Problem, TagValues? Tags);
