// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Media;

/// <summary>What one media session reports: its track, and whether it is playing.</summary>
public sealed record MediaSessionState(NowPlaying Track, bool IsPlaying);
