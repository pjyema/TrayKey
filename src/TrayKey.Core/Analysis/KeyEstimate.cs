// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Music;

namespace TrayKey.Core.Analysis;

/// <summary>
/// What the app shows for key: the smoothed result of many detector readings, not any one of them. <c>Confidence</c> is the share of the recent,
/// time-weighted evidence that points at <c>Key</c>: agreement across readings, <b>not</b> a detector's softmax, which S-KEY's model card says is not
/// calibrated. <c>CamelotConfidence</c> counts the key <i>or its relative</i>, the two keys that share a Camelot number: real music
/// confuses them constantly and harmonic mixing rarely minds, so it is usually much higher. <c>IsSettled</c> is false while too little
/// audio has been heard for the answer to mean much.
/// </summary>
public sealed record KeyEstimate(
    MusicalKey Key,
    double Confidence,
    double CamelotConfidence,
    bool IsSettled,
    double EvidenceSeconds);
