// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Music;

namespace TrayKey.Core.Song;

/// <summary>A stretch of a song in one key, from <paramref name="StartSeconds"/> to <paramref name="EndSeconds"/>.</summary>
public sealed record KeySection(double StartSeconds, double EndSeconds, MusicalKey Key);
