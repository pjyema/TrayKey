// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;
using TrayKey.Core.Tracking;

namespace TrayKey.Core.Song;

/// <summary>The overall key and BPM of one whole song, as a <see cref="SongReport"/> would have them, for a host that needs nothing else.
/// </summary>
/// <param name="Key">The key the live path showed for longest, or <c>null</c> (a silent song, or no key detector).</param>
/// <param name="Tempo">The typical tempo the live path showed, or <c>null</c>.</param>
public sealed record SongKeyAndTempo(KeyEstimate? Key, TempoEstimate? Tempo);
