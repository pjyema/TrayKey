// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Localization;

/// <summary>Which key detector is behind the current reading, so the UI can say so.</summary>
internal enum KeyDetectionMode
{
    Full,

    Basic,

    Unavailable,
}
