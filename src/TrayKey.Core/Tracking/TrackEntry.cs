// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Media;

namespace TrayKey.Core.Tracking;

/// <summary>A track a media session announced, with the best key and tempo heard for it.</summary>
public sealed record TrackEntry(NowPlaying Track, KeyEstimate? Key, TempoEstimate? Tempo);
