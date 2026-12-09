// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>One stretch of a recording in which the music is in one key.</summary>
public readonly record struct LocalKeySegment(double StartSeconds, double EndSeconds, MusicalKey Key);
