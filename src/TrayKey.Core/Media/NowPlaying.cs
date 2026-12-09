// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Media;

/// <summary>What a media session says is playing. Two values are the same track when all three fields match.</summary>
/// <remarks>Held in memory only: titles are never logged by default and never leave the machine.</remarks>
public sealed record NowPlaying(string Title, string Artist, string SourceApp);
