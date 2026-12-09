// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.App;

namespace TrayKey.Tray.Onboarding;

/// <summary>What the welcome needs from the app that shows it: the facts and settings it shows now, the reading the tray's icon shows
/// (asked only as a welcome opens), and where its choices go.</summary>
internal sealed record WelcomeBindings(
    Func<WelcomeFacts> Facts,
    Func<TraySettings> Settings,
    Func<bool> StartWithWindows,
    Func<ListeningReading?> Heard,
    Action<Func<TraySettings, TraySettings>> Change,
    Action<bool> SetStartWithWindows,
    Action OpenSettings,
    Func<int>? LightDelayMilliseconds = null);
