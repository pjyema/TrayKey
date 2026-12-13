// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>A file attached to a release: its name, where GitHub serves it from, its size in bytes and, when GitHub's reply gave one, its SHA-256
/// as 64 lowercase hex digits. The hash is one of the two values a download is checked against; it is <c>null</c> when the reply had none.</summary>
public sealed record ReleaseAsset(string Name, Uri DownloadUrl, long Size, string? Sha256 = null);
