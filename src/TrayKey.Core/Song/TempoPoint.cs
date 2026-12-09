// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>The tempo the live path showed at one moment of the song.</summary>
public sealed record TempoPoint(double AtSeconds, double Bpm);
