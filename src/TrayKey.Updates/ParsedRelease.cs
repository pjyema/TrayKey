// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Updates;

/// <summary>A release read from GitHub's JSON: its version to compare, and what is told about it if it is newer.</summary>
internal sealed record ParsedRelease(SemanticVersion Version, ReleaseInfo Info);
