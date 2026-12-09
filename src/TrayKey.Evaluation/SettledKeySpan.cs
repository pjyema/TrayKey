// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>One stretch of a replay during which a settled key estimate was on display: when the reading was taken, how long the estimate
/// stayed up, and what it showed.</summary>
public sealed record SettledKeySpan(double AtSeconds, double Seconds, KeyEstimate Estimate);
