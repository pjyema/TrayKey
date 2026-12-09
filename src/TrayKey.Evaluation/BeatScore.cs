// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2014 Colin Raffel
// SPDX-License-Identifier: GPL-3.0-or-later AND MIT
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>How a beat annotation was matched by another, for one track. The F-measure (precision and recall, a beat being right within 70 ms of a
/// reference beat that no other uses) and the continuity scores (CMLc, CMLt, AMLc, AMLt) are <c>mir_eval.beat</c>'s; the median signed
/// error (positive: the estimate is late) and the most estimated beats in any one second before the trim (what a flash limit looks at) are
/// this project's own, for a light that follows the beat. The beat counts are those scored, after the trim.</summary>
public sealed record BeatScore(
    double FMeasure,
    double Cmlc,
    double Cmlt,
    double Amlc,
    double Amlt,
    double? MedianSignedErrorSeconds,
    int MostBeatsInASecond,
    int ReferenceBeats,
    int EstimatedBeats);
