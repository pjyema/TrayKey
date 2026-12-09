// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The three settings the update check adds: defaults for a file that lacks them, so an existing user sees no change, and a round
/// trip.</summary>
public sealed class UpdateSettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-update-settings-");

    private string PathOf() => Path.Combine(directory.FullName, "settings.json");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public void TheDefaults_AreOn_NeverChecked_NothingAnnounced()
    {
        var defaults = new TraySettings();

        Assert.True(defaults.CheckForUpdates);
        Assert.Null(defaults.LastUpdateCheck);
        Assert.Null(defaults.AnnouncedUpdateVersion);
    }

    [Fact]
    public void AFileFromBeforeTheCheck_GivesTheDefaults_AndNothingElseChanges()
    {
        File.WriteAllText(PathOf(), """{ "Version": 4, "ShowNotes": false, "Notation": "Camelot", "FirstRunDone": true }""");

        TraySettings loaded = new SettingsStore(PathOf()).Load();

        Assert.True(loaded.CheckForUpdates);
        Assert.Null(loaded.LastUpdateCheck);
        Assert.Null(loaded.AnnouncedUpdateVersion);
        Assert.False(loaded.ShowNotes);
        Assert.Equal(KeyNotationStyle.Camelot, loaded.Notation);
    }

    [Fact]
    public void WhatIsSaved_IsWhatComesBack()
    {
        var store = new SettingsStore(PathOf());
        var saved = new TraySettings
        {
            CheckForUpdates = false,
            LastUpdateCheck = new DateTimeOffset(2026, 11, 21, 12, 30, 45, TimeSpan.Zero),
            AnnouncedUpdateVersion = "1.5.0-beta.2",
        };

        store.Save(saved);

        Assert.Equal(saved, store.Load());
    }

    [Theory]
    [InlineData("\"CheckForUpdates\": \"yes\", \"LastUpdateCheck\": 5, \"AnnouncedUpdateVersion\": 7")]
    [InlineData("\"CheckForUpdates\": null, \"LastUpdateCheck\": \"yesterday\", \"AnnouncedUpdateVersion\": \"\"")]
    public void ValuesThatCannotBeRead_AreTheDefaults(string fields)
    {
        File.WriteAllText(PathOf(), "{ " + fields + " }");

        TraySettings loaded = new SettingsStore(PathOf()).Load();

        Assert.True(loaded.CheckForUpdates);
        Assert.Null(loaded.LastUpdateCheck);
        Assert.Null(loaded.AnnouncedUpdateVersion);
    }
}
