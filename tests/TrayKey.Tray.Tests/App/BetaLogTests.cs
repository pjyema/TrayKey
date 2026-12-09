// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>What marks a build as a beta (its log is more detailed) and how a change of settings is written in that log.</summary>
public sealed class BetaLogTests
{
    [Theory]
    [InlineData("1.0.0-beta.18", true)]
    [InlineData("1.0.0-rc.1", true)]
    [InlineData("1.0.0", false)]
    [InlineData("1.1.0", false)]
    public void AVersionWithAPreReleasePart_IsABeta(string version, bool beta) =>
        Assert.Equal(beta, AppVersion.IsBetaVersion(version));

    [Fact]
    public void NoChange_WritesNothing() =>
        Assert.Empty(SettingsDiff.Describe(new TraySettings(), new TraySettings()));

    [Fact]
    public void EachSettingThatChanged_IsOneLine_WithTheOldAndTheNewValue()
    {
        var before = new TraySettings();
        TraySettings after = before with { Notation = KeyNotationStyle.Camelot, ShowNotes = !before.ShowNotes };

        string[] lines = [.. SettingsDiff.Describe(before, after)];

        Assert.Contains($"Notation: {before.Notation} -> Camelot", lines);
        Assert.Contains($"ShowNotes: {before.ShowNotes} -> {after.ShowNotes}", lines);
        Assert.Equal(2, lines.Length);
    }

    [Fact]
    public void ADevice_IsWrittenByItsName_AndWindowsDefaultAsNone()
    {
        var before = new TraySettings();
        TraySettings chosen = before with { InputDevice = new AudioDevice("{id}", "Headset (ULT WEAR)") };

        Assert.Equal(["InputDevice: none -> Headset (ULT WEAR)"], SettingsDiff.Describe(before, chosen));
        Assert.Equal(["InputDevice: Headset (ULT WEAR) -> none"], SettingsDiff.Describe(chosen, before));
    }
}
