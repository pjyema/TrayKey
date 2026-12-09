// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>A file attached to a release: its name, where GitHub serves it from and its size in bytes.</summary>
public sealed record ReleaseAsset(string Name, Uri DownloadUrl, long Size);
