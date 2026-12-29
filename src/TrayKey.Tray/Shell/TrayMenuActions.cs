// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Shell;

/// <summary>What the tray menu's items do, handed over by the app so the menu itself needs no audio, window or settings to be built. The device
/// menus ask <paramref name="ListDevices"/> which devices are plugged in each time they open, and <paramref name="ChooseDevice"/> is given a
/// source and the device chosen for it, or <c>null</c> for Windows' default. <paramref name="CheckForUpdates"/>
/// and <paramref name="InstallUpdate"/> are given only when the optional update component is installed: without them the menu has no item
/// for either.</summary>
internal sealed record TrayMenuActions(
    Action ShowPanel,
    Action TogglePinned,
    Action CopyKeyAndBpm,
    Action<BpmRange> ChooseBpmRange,
    Func<Task> TogglePause,
    Func<Task> ToggleMicrophone,
    Func<AudioSource, IReadOnlyList<AudioDevice>> ListDevices,
    Action<AudioSource, AudioDevice?> ChooseDevice,
    Action ToggleStartup,
    Action AnalyseSong,
    Action AnalyseFolder,
    Action OpenSettings,
    Action OpenLogFolder,
    Action CopyDiagnostics,
    Func<Task> Quit,
    Action? CheckForUpdates = null,
    Action? InstallUpdate = null);
