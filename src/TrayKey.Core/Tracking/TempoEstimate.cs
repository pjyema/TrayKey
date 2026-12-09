// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Tracking;

/// <summary>What the app should show for tempo.</summary>
/// <param name="Bpm">The tempo to display.</param>
/// <param name="Confidence">
/// Share of recent evidence within 2% of <paramref name="Bpm"/>, 0-1. Low when the octave is in
/// doubt (evidence split between, say, 87 and 174) or the pulse is weak.
/// </param>
/// <param name="IsSettled">False while too little audio has been heard for the answer to mean much.</param>
/// <param name="EvidenceSeconds">How much recent audio the estimate rests on, after decay.</param>
public sealed record TempoEstimate(double Bpm, double Confidence, bool IsSettled, double EvidenceSeconds);
