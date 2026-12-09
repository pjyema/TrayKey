// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>A step of analysing a song: <paramref name="Stage"/> has started, or (<paramref name="Finished"/>) has ended. A stage with no
/// detector to run is never reported. <see cref="SongStage.Done"/> is reported once, finished, when the report is complete.</summary>
public readonly record struct SongProgress(SongStage Stage, bool Finished = false);
