// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

internal sealed record KeySummary
{
    public required int TrackCount { get; init; }
    public required int ExactCount { get; init; }
    public required double ExactShare { get; init; }
    public required double MeanMirex { get; init; }

    /// <summary>Mean MIREX counting a fifth below as 0.5 too, the convention of S-KEY's paper, about 0.02-0.03 above
    /// <see cref="MeanMirex"/>. For comparing with published figures only; decisions use <see cref="MeanMirex"/>.</summary>
    public double? MeanMirexBothFifths { get; init; }

    /// <summary>Share of tracks whose key shown longest has the right key signature (Camelot number), either letter.</summary>
    public double? KeySignatureShare { get; init; }

    public double? MeanOnKeyShare { get; init; }
    public double? MeanMixableShare { get; init; }

    /// <summary>With <c>--local-keys</c>, over the tracks that had a timeline.</summary>
    public double? MeanLocalOnKeyShare { get; init; }
    public double? MeanLocalMixableShare { get; init; }
    public double? MedianSettleSeconds { get; init; }

    /// <summary>Every key change on display, over every minute a key was on display: all the tracks together.</summary>
    public double? KeyChangesPerMinute { get; init; }

    public required IReadOnlyDictionary<string, int> ErrorBreakdown { get; init; }
}
