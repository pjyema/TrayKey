// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Logging;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The hotkeys the settings hold, registered against Windows itself with combinations no person would bind (Win+Ctrl+Alt+Shift with F22 and F23),
/// never the panel's default. A session that cannot register a hotkey at all skips: that is the machine, not the code.
/// </summary>
[Collection(WindowsCollection.Name)]
public sealed class HotkeyCoordinatorTests : IDisposable
{
    private const HotkeyModifiers AllFour = HotkeyModifiers.Alt | HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Windows;

    private static readonly Hotkey F22 = new(AllFour, Keys.F22);
    private static readonly Hotkey F23 = new(AllFour, Keys.F23);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-hotkeys-");
    private readonly RollingFileLog log;
    private readonly List<(string Title, string Text)> balloons = [];
    private readonly NotificationPolicy notifications = new();
    private HotkeyCoordinator? coordinator;

    public HotkeyCoordinatorTests() => log = new RollingFileLog(directory.FullName);

    public void Dispose()
    {
        coordinator?.Dispose();
        directory.Delete(recursive: true);
    }

    private HotkeyCoordinator Made() =>
        coordinator = new HotkeyCoordinator(log, notifications, (title, text) => balloons.Add((title, text)), _ => { });

    private static TraySettings Wanting(Hotkey? panel, Hotkey? copy) => new() { PanelHotkey = panel, CopyHotkey = copy };

    private static void SkipUnlessHotkeysWork()
    {
        using var probe = new HotkeyManager();
        string? outcome = probe.Set(HotkeyAction.TogglePanel, F23);
        if (outcome is not null && !outcome.Contains("already used", StringComparison.Ordinal))
        {
            Assert.Skip("this session cannot register global hotkeys: " + outcome);
        }
    }

    [Fact]
    public void WhatTheSettingsHold_IsRegistered_AndNobodyIsToldAnything()
    {
        SkipUnlessHotkeysWork();
        HotkeyCoordinator hotkeys = Made();

        hotkeys.Register(Wanting(F23, F22));

        Assert.Equal(F23, hotkeys.Of(HotkeyAction.TogglePanel));
        Assert.Equal(F22, hotkeys.Of(HotkeyAction.CopyKeyAndBpm));
        Assert.Empty(balloons);
        Assert.Null(hotkeys.PanelHotkeyProblem);
    }

    [Fact]
    public void ACombinationAnotherProgramHolds_IsToldOnce_AndTheLogSaysWhy()
    {
        SkipUnlessHotkeysWork();
        using var otherProgram = new HotkeyManager();
        Assert.Null(otherProgram.Set(HotkeyAction.TogglePanel, F22));
        HotkeyCoordinator hotkeys = Made();

        hotkeys.Register(Wanting(F23, F22));
        hotkeys.Register(Wanting(F23, F22));      // the same cause again, inside its back-off

        Assert.Single(balloons);
        Assert.Contains(F22.ToString(), balloons[0].Text, StringComparison.Ordinal);
        Assert.Null(hotkeys.Of(HotkeyAction.CopyKeyAndBpm));
        Assert.Contains(log.Recent(10), entry => entry.Message.Contains("not registered", StringComparison.Ordinal));
    }

    [Fact]
    public void ARefusalFromSettings_IsAnswered_AndTheOldCombinationStays()
    {
        SkipUnlessHotkeysWork();
        using var otherProgram = new HotkeyManager();
        Assert.Null(otherProgram.Set(HotkeyAction.CopyKeyAndBpm, F22));
        HotkeyCoordinator hotkeys = Made();
        hotkeys.Register(Wanting(F23, null));

        string? problem = hotkeys.TryRegister(HotkeyAction.TogglePanel, F22);

        Assert.NotNull(problem);
        Assert.Equal(F23, hotkeys.Of(HotkeyAction.TogglePanel));
    }

    [Fact]
    public void WhatTheCoordinatorHeld_IsFreeAgainOnceItIsDisposed()
    {
        SkipUnlessHotkeysWork();
        HotkeyCoordinator hotkeys = Made();
        hotkeys.Register(Wanting(F23, null));

        hotkeys.Dispose();

        using var next = new HotkeyManager();
        Assert.Null(next.Set(HotkeyAction.TogglePanel, F23));
    }
}
