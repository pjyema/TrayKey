// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The tray menu's microphone item: where it is, what it says, that it only asks, and that its check follows the app.</summary>
[Collection(WindowsCollection.Name)]
public class TrayMicrophoneItemTests
{
    private static TrayContextMenu MenuAsking(Action onToggle) => new(
        new TrayMenuActions(
            () => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask,
            () =>
            {
                onToggle();
                return Task.CompletedTask;
            },
            _ => [], (_, _) => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => Task.CompletedTask),
        keyModelMissing: false, new TraySettings(), startsWithWindows: false);

    [Fact]
    public void TheItem_FollowsPause_SaysWhatItDoes_AndStartsUnchecked()
    {
        using TrayContextMenu menu = MenuAsking(() => { });
        IList<ToolStripItem> items = [.. menu.Menu.Items.Cast<ToolStripItem>()];

        Assert.Equal(items.IndexOf(menu.Pause) + 1, items.IndexOf(menu.Microphone));
        Assert.Equal("Listen through the microphone", menu.Microphone.Text);
        Assert.False(menu.Microphone.Checked);
    }

    [Fact]
    public void ChoosingTheItem_Asks_AndLeavesTheCheckToTheApp()
    {
        int asked = 0;
        using TrayContextMenu menu = MenuAsking(() => asked++);

        menu.Microphone.PerformClick();

        Assert.Equal(1, asked);
        Assert.False(menu.Microphone.Checked, "the app says when it is on");

        menu.ShowMicrophone(on: true);
        Assert.True(menu.Microphone.Checked);

        menu.ShowMicrophone(on: false);
        Assert.False(menu.Microphone.Checked);
    }

    [Fact]
    public void AChangeOfLanguage_KeepsTheCheckAndTranslatesTheWords()
    {
        using TrayContextMenu menu = MenuAsking(() => { });
        menu.ShowMicrophone(on: true);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            menu.ApplyText(paused: false);

            Assert.Equal("Escuchar con el micrófono", menu.Microphone.Text);
            Assert.True(menu.Microphone.Checked);
        }
    }
}
