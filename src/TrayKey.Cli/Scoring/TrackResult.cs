// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>What an evaluation measured of one track.</summary>
internal sealed record TrackResult(
    LabelledTrack Track,
    ReplayStatistics? Statistics,
    MusicalKey? Overall,
    double? Mirex,
    double? OnKey,
    double? Mixable,
    MusicalKey? OracleKey,
    double? LocalOnKey = null,
    double? LocalMixable = null);
