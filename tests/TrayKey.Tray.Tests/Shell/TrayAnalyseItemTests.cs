// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The tray menu's <i>Analyse a song…</i>: above Settings, asks the host, and says its words in the language the app speaks.</summary>
[Collection(WindowsCollection.Name)]
public sealed class TrayAnalyseItemTests
{
    private static TrayContextMenu MenuAsking(Action onAnalyse, Action? onFolder = null) => new(
        new TrayMenuActions(
            () => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask, () => Task.CompletedTask,
            _ => [], (_, _) => { }, () => { }, onAnalyse, onFolder ?? (() => { }), () => { }, () => { }, () => { }, () => Task.CompletedTask),
        keyModelMissing: false, new TraySettings(), startsWithWindows: false);

    [Fact]
    public void TheItem_SaysAnalyseASong_SitsAboveSettings_AndItsClickAsksTheHost()
    {
        int asked = 0;
        using TrayContextMenu menu = MenuAsking(() => asked++);

        Assert.Equal("Analyse a song…", menu.AnalyseSong.Text);
        int analyse = menu.Menu.Items.IndexOf(menu.AnalyseSong);
        Assert.True(analyse > 0 && menu.Menu.Items[analyse + 1] == menu.AnalyseFolder);
        Assert.Equal("Settings…", menu.Menu.Items[analyse + 2].Text);

        menu.AnalyseSong.PerformClick();

        Assert.Equal(1, asked);
    }

    [Fact]
    public void TheFolderItem_AsksTheHost_AndIsGreyedWithoutTheSongAnalyser()
    {
        int asked = 0;
        using TrayContextMenu menu = MenuAsking(() => { }, () => asked++);

        Assert.Equal("Analyse a folder…", menu.AnalyseFolder.Text);
        menu.AnalyseFolder.PerformClick();
        Assert.Equal(1, asked);

        menu.AnalyserInstalled = false;

        Assert.False(menu.AnalyseFolder.Enabled);
        Assert.Equal("Analyse a folder… (not installed)", menu.AnalyseFolder.Text);
    }

    [Fact]
    public void InSpanish_TheItemSaysSo_AndGoingBackIsEnglish()
    {
        using TrayContextMenu menu = MenuAsking(() => { });

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            menu.ApplyText(paused: false);

            Assert.Equal("Analizar una canción…", menu.AnalyseSong.Text);
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            menu.ApplyText(paused: false);

            Assert.Equal("Analyse a song…", menu.AnalyseSong.Text);
        }
    }

    [Fact]
    public void WithoutTheSongAnalyser_TheItemStaysInPlace_GreyedAndSayingSo_InBothLanguages_AndComesBack()
    {
        using TrayContextMenu menu = MenuAsking(() => { });
        int before = menu.Menu.Items.IndexOf(menu.AnalyseSong);

        menu.AnalyserInstalled = false;

        Assert.False(menu.AnalyseSong.Enabled);
        Assert.Equal("Analyse a song… (not installed)", menu.AnalyseSong.Text);
        Assert.Equal(before, menu.Menu.Items.IndexOf(menu.AnalyseSong));
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            menu.ApplyText(paused: false);

            Assert.Equal("Analizar una canción… (no instalado)", menu.AnalyseSong.Text);
            Assert.False(menu.AnalyseSong.Enabled);
        }

        menu.AnalyserInstalled = true;

        Assert.True(menu.AnalyseSong.Enabled);
        Assert.Equal("Analyse a song…", menu.AnalyseSong.Text);
    }
}
