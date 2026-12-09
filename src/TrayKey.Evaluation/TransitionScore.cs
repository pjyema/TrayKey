// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>What a listener saw when one track changed into another: when it happened on the replay's timeline; how long until the display showed
/// the new track's key settled (<c>null</c> if never); how long a settled key other than the new track's stayed up (showing nothing
/// settled is not wrong: a provisional display is not an answer); and how long until the new key was on display at all, provisional
/// (faded, with a "?") or settled.</summary>
public sealed record TransitionScore(double BoundarySeconds, double? SecondsToNewKey, double WrongSeconds, double? SecondsToFirstShown = null);
