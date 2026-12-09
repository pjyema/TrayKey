// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Scoring;

/// <summary>What <see cref="FolderScoring.Run"/> found: the scores in manifest order, or the exit code to leave with (an error has been
/// printed).</summary>
internal sealed record FolderScoringResult<TScore>(int ExitCode, IReadOnlyList<TrackScore<TScore>> Tracks, string Source);
