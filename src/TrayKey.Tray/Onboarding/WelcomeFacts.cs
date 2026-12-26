// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Hotkeys;

namespace TrayKey.Tray.Onboarding;

/// <summary>What the app knows when it opens the welcome and the words depend on: whether the key model is in place, and what Windows actually
/// holds for showing the panel and for copying (<c>null</c> when none), so the welcome never promises a shortcut that does nothing. The
/// certainty scale is the one of the detector that makes the readings, so the word under the key means what it means in the panel
/// (<c>null</c>: the fused detector's). Whether this copy has the update checker changes what the welcome may promise about the network.</summary>
internal readonly record struct WelcomeFacts(
    bool KeyModelPresent, Hotkey? PanelHotkey, Hotkey? CopyHotkey, KeyCertaintyScale? CertaintyScale = null, bool ChecksForUpdates = false);
