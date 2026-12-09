// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Scoring;

/// <summary>One track's score, under the audio's file name (never its path: reports get committed).</summary>
internal sealed record TrackScore<TScore>(string Name, TScore Score);
