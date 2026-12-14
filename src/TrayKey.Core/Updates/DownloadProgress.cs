// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>How far a download has come. <see cref="TotalBytes"/> is the size the release states for the file.</summary>
public readonly record struct DownloadProgress(long ReceivedBytes, long TotalBytes);
