// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>A stretch of a track and the label it carries: a chord, a beat's name, whatever the file annotates. Times are seconds.</summary>
public readonly record struct LabeledInterval(double Start, double End, string Label);
