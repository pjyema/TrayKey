// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>A published release that is newer than the running app. <see cref="Version"/> is the release's version without a leading "v"
/// (<c>1.5.0</c>), and <see cref="PageUrl"/> its page on GitHub, which the update checker builds itself and never copies from the response.
/// <see cref="Installer"/> and <see cref="Checksums"/> are the setup program and <c>SHA256SUMS.txt</c> when the release has them; nothing
/// downloads them yet.</summary>
public sealed record ReleaseInfo(string Version, Uri PageUrl, string Notes, ReleaseAsset? Installer, ReleaseAsset? Checksums);
