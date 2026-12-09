// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Onboarding;

/// <summary>A line of the welcome, and the word in it that opens Settings, if one does.</summary>
internal sealed record WelcomeLine(string Text, string? Link = null);
