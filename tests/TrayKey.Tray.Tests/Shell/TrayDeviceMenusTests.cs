// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The tray menu's two device submenus: where they are, that they ask Windows when the menu opens, what clicking a line asks of the app,
/// and that a change of language translates them.</summary>
[Collection(WindowsCollection.Name)]
public class TrayDeviceMenusTests
{
    private static readonly AudioDevice Speakers = new("out-1", "Speakers (Realtek)");
    private static readonly AudioDevice Headphones = new("out-2", "Headphones & Co");
    private static readonly AudioDevice Headset = new("in-1", "Headset");

    /// <summary>A menu over a PC with two outputs and one microphone, which records what the person chose and how often Windows was asked.</summary>
    private sealed class Rig : IDisposable
    {
        public Rig(TraySettings? settings = null)
        {
            Menu = new TrayContextMenu(
                new TrayMenuActions(
                    () => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask, () => Task.CompletedTask,
                    source =>
                    {
                        Listed++;
                        return source == AudioSource.Microphone ? [Headset] : [Speakers, Headphones];
                    },
                    (source, device) => Chosen.Add((source, device)),
                    () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => Task.CompletedTask),
                keyModelMissing: false, settings ?? new TraySettings(), startsWithWindows: false);
        }

        public TrayContextMenu Menu { get; }

        public int Listed { get; private set; }

        public List<(AudioSource Source, AudioDevice? Device)> Chosen { get; } = [];

        public void Dispose() => Menu.Dispose();
    }

    private static string[] Lines(ToolStripMenuItem submenu) =>
        [.. submenu.DropDownItems.Cast<ToolStripItem>().Select(item => item.Text ?? string.Empty)];

    private static bool[] Checks(ToolStripMenuItem submenu) => [.. submenu.DropDownItems.Cast<ToolStripMenuItem>().Select(item => item.Checked)];

    [Fact]
    public void TheTwoSubmenus_FollowTheMicrophoneItem_InThatOrder()
    {
        using var rig = new Rig();
        IList<ToolStripItem> items = [.. rig.Menu.Menu.Items.Cast<ToolStripItem>()];

        Assert.Equal(items.IndexOf(rig.Menu.Microphone) + 1, items.IndexOf(rig.Menu.OutputDevices));
        Assert.Equal(items.IndexOf(rig.Menu.OutputDevices) + 1, items.IndexOf(rig.Menu.InputDevices));
        Assert.Equal("Output device", rig.Menu.OutputDevices.Text);
        Assert.Equal("Input device", rig.Menu.InputDevices.Text);
    }

    [Fact]
    public void BeforeTheMenuHasOpened_WindowsIsNotAsked_AndWindowsDefaultIsTheOnlyLine()
    {
        using var rig = new Rig();

        Assert.Equal(0, rig.Listed);
        Assert.Equal(["Windows default"], Lines(rig.Menu.OutputDevices));
        Assert.True(rig.Menu.OutputDevices.HasDropDownItems);      // so that the item has its arrow and opens
    }

    [Fact]
    public void WhenTheMenuIsAboutToOpen_EachSubmenuListsTheDevicesOfItsKind()
    {
        using var rig = new Rig();

        rig.Menu.RefreshDevices();

        Assert.Equal(["Windows default", "Speakers (Realtek)", "Headphones && Co"], Lines(rig.Menu.OutputDevices));
        Assert.Equal(["Windows default", "Headset"], Lines(rig.Menu.InputDevices));
    }

    [Fact]
    public void TheSavedChoice_IsCheckedOnceTheDevicesAreListed()
    {
        using var rig = new Rig(new TraySettings { OutputDevice = Headphones, InputDevice = null });

        rig.Menu.RefreshDevices();

        Assert.Equal([false, false, true], Checks(rig.Menu.OutputDevices));
        Assert.Equal([true, false], Checks(rig.Menu.InputDevices));
    }

    [Fact]
    public void AChoiceThatIsNotPluggedIn_IsStillListed_AndChecked()
    {
        using var rig = new Rig(new TraySettings { InputDevice = new AudioDevice("in-9", "Studio mic") });

        rig.Menu.RefreshDevices();

        Assert.Equal(["Windows default", "Headset", "Studio mic (not connected)"], Lines(rig.Menu.InputDevices));
        Assert.Equal([false, false, true], Checks(rig.Menu.InputDevices));
    }

    [Fact]
    public void ClickingALine_AsksTheAppForThatDeviceOnThatSource_AndWindowsDefaultAsksForNone()
    {
        using var rig = new Rig();
        rig.Menu.RefreshDevices();

        ((ToolStripMenuItem)rig.Menu.OutputDevices.DropDownItems[1]).PerformClick();
        ((ToolStripMenuItem)rig.Menu.InputDevices.DropDownItems[0]).PerformClick();

        Assert.Equal([(AudioSource.ThisPc, (AudioDevice?)Speakers), (AudioSource.Microphone, null)], rig.Chosen);
    }

    [Fact]
    public void TheMenuDoesNotMarkTheChoiceItself_TheAppSaysWhatWasChosen()
    {
        using var rig = new Rig();
        rig.Menu.RefreshDevices();

        ((ToolStripMenuItem)rig.Menu.OutputDevices.DropDownItems[1]).PerformClick();

        Assert.False(Checks(rig.Menu.OutputDevices)[1]);

        rig.Menu.ShowDevices(Speakers, input: null);
        rig.Menu.RefreshDevices();

        Assert.Equal([false, true, false], Checks(rig.Menu.OutputDevices));
    }

    [Fact]
    public void AnAmpersandInADevicesName_IsNotAMnemonic()
    {
        using var rig = new Rig();
        rig.Menu.RefreshDevices();

        ToolStripItem line = rig.Menu.OutputDevices.DropDownItems[2];

        Assert.Equal("Headphones && Co", line.Text);      // WinForms shows "&&" as one "&", and "& C" would underline the C
    }

    [Fact]
    public void AChangeOfLanguage_TranslatesTheSubmenus_AndKeepsTheChecks()
    {
        using var rig = new Rig(new TraySettings { OutputDevice = Speakers });
        rig.Menu.RefreshDevices();

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            rig.Menu.ApplyText(paused: false);

            Assert.Equal("Dispositivo de salida", rig.Menu.OutputDevices.Text);
            Assert.Equal("Dispositivo de entrada", rig.Menu.InputDevices.Text);
            Assert.Equal(["Predeterminado de Windows", "Speakers (Realtek)", "Headphones && Co"], Lines(rig.Menu.OutputDevices));
            Assert.Equal([false, true, false], Checks(rig.Menu.OutputDevices));
        }
    }
}
