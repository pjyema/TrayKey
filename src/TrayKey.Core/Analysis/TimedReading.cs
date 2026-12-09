// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>A <see cref="ListeningReading"/> and when, in the audio's own timeline, it was taken.</summary>
public sealed record TimedReading(double AtSeconds, ListeningReading Reading);
