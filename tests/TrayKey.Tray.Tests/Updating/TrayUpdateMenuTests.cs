// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The tray menu's two update items: present only when the app is given something to do for them (the optional component is installed),
/// beside Settings, the second one only while a newer version is known, and spoken in the app's language.</summary>
[Collection(WindowsCollection.Name)]
public sealed class TrayUpdateMenuTests
{
    private static TrayContextMenu Menu(Action? check = null, Action? open = null) => new(
        new TrayMenuActions(
            () => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask, () => Task.CompletedTask,
            _ => [], (_, _) => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => Task.CompletedTask,
            check, open),
        keyModelMissing: false, new TraySettings(), startsWithWindows: false);

    [Fact]
    public void WithoutTheUpdateComponent_TheMenuHasNeitherItem()
    {
        using TrayContextMenu menu = Menu();

        Assert.Null(menu.CheckForUpdates);
        Assert.Null(menu.OpenReleasePage);
        Assert.DoesNotContain(
            menu.Menu.Items.Cast<ToolStripItem>(), item => item.Text?.Contains("update", StringComparison.OrdinalIgnoreCase) == true);
        menu.ShowAvailableUpdate("1.5.0");      // nothing to show it in, and no failure
    }

    [Fact]
    public void WithIt_CheckForUpdatesSitsBelowSettings_AndItsClickAsksTheHost()
    {
        int asked = 0;
        using TrayContextMenu menu = Menu(check: () => asked++, open: () => { });
        int settings = menu.Menu.Items.Cast<ToolStripItem>().ToList().FindIndex(item => item.Text == "Settings…");

        Assert.Same(menu.CheckForUpdates, menu.Menu.Items[settings + 1]);
        Assert.Same(menu.OpenReleasePage, menu.Menu.Items[settings + 2]);
        Assert.Equal("Check for updates…", menu.CheckForUpdates!.Text);

        menu.CheckForUpdates.PerformClick();

        Assert.Equal(1, asked);
    }

    // Available is the item's own visibility: Visible is false for any item of a menu that is not on screen.
    [Fact]
    public void TheReleasePageItem_IsHiddenUntilANewerVersionIsKnown_ThenNamesItAndOpensIt()
    {
        int opened = 0;
        using TrayContextMenu menu = Menu(check: () => { }, open: () => opened++);
        Assert.False(menu.OpenReleasePage!.Available);

        menu.ShowAvailableUpdate("1.5.0");

        Assert.True(menu.OpenReleasePage.Available);
        Assert.Equal("Open release page for 1.5.0", menu.OpenReleasePage.Text);
        menu.OpenReleasePage.PerformClick();
        Assert.Equal(1, opened);

        menu.ShowAvailableUpdate(null);

        Assert.False(menu.OpenReleasePage.Available);
    }

    [Fact]
    public void InSpanish_BothItemsSpeakIt_AndTheVersionIsKept()
    {
        using TrayContextMenu menu = Menu(check: () => { }, open: () => { });
        menu.ShowAvailableUpdate("1.5.0");

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            menu.ApplyText(paused: false);

            Assert.Equal("Buscar actualizaciones…", menu.CheckForUpdates!.Text);
            Assert.Equal("Abrir la página de la versión 1.5.0", menu.OpenReleasePage!.Text);
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            menu.ApplyText(paused: false);

            Assert.Equal("Open release page for 1.5.0", menu.OpenReleasePage!.Text);
        }
    }
}
