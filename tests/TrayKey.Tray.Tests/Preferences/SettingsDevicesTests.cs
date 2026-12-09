// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The two device boxes of the Sound card in Settings: the same lists as the tray menu's submenus (Windows' default first, the devices
/// plugged in, the choice if it is not plugged in), and a choice is raised as <c>DeviceChosen</c>, for the app to save and move the capture,
/// never as a change of settings by the window itself.</summary>
[Collection(WindowsCollection.Name)]
public sealed class SettingsDevicesTests
{
    private static readonly AudioDevice Speakers = new("{out-1}", "Speakers");
    private static readonly AudioDevice Headphones = new("{out-2}", "Headphones (ULT WEAR)");
    private static readonly AudioDevice Headset = new("{in-1}", "Headset (ULT WEAR)");
    private static readonly AudioDevice MicArray = new("{in-2}", "Microphone Array");

    private static IReadOnlyList<AudioDevice> Plugged(AudioSource source) =>
        source == AudioSource.Microphone ? [MicArray, Headset] : [Speakers, Headphones];

    private static SettingsWindow Make(TraySettings? settings = null)
    {
        var window = new SettingsWindow(settings ?? new TraySettings(), startWithWindows: false, (_, _) => null, listDevices: Plugged)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
        };
        window.Show();
        return window;
    }

    private static ComboBox Box(Control window, string name) =>
        TextWalk.Descendants(window).OfType<ComboBox>().Single(box => box.AccessibleName == name);

    private static string[] Items(ComboBox box) => [.. box.Items.Cast<object>().Select(item => item.ToString()!)];

    [Fact]
    public void TheSoundCard_HasBothBoxes_ListingWindowsDefaultFirst_AndTheDevicesPluggedIn()
    {
        using SettingsWindow window = Make();

        Assert.Equal(["Windows default", "Speakers", "Headphones (ULT WEAR)"], Items(Box(window, "Output device")));
        Assert.Equal(["Windows default", "Microphone Array", "Headset (ULT WEAR)"], Items(Box(window, "Input device")));
        Assert.Contains(TextWalk.Of(window).Select(text => text.Text), text => text == "Sound");
        Assert.Equal("Windows default", Box(window, "Output device").SelectedItem?.ToString());
        Assert.Equal("Windows default", Box(window, "Input device").SelectedItem?.ToString());
    }

    [Fact]
    public void AStoredChoice_IsShown_AndOneThatIsNotPluggedInIsListedAsNotConnected()
    {
        using SettingsWindow window = Make(new TraySettings
        {
            InputDevice = Headset,
            OutputDevice = new AudioDevice("{out-9}", "USB DAC"),
        });

        Assert.Equal("Headset (ULT WEAR)", Box(window, "Input device").SelectedItem?.ToString());
        Assert.Equal("USB DAC (not connected)", Box(window, "Output device").SelectedItem?.ToString());
    }

    [Fact]
    public void ChoosingTheHeadset_RaisesDeviceChosen_ForTheMicrophone_AndNoChange()
    {
        using SettingsWindow window = Make();
        var chosen = new List<(AudioSource Source, AudioDevice? Device)>();
        int changes = 0;
        window.DeviceChosen += (_, choice) => chosen.Add((choice.Source, choice.Device));
        window.Changed += (_, _) => changes++;
        ComboBox box = Box(window, "Input device");

        box.SelectedItem = box.Items.Cast<object>().Single(item => item.ToString() == "Headset (ULT WEAR)");

        Assert.Equal([(AudioSource.Microphone, (AudioDevice?)Headset)], chosen);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void ChoosingWindowsDefaultAgain_RaisesNull()
    {
        using SettingsWindow window = Make(new TraySettings { OutputDevice = Headphones });
        var chosen = new List<(AudioSource Source, AudioDevice? Device)>();
        window.DeviceChosen += (_, choice) => chosen.Add((choice.Source, choice.Device));

        Box(window, "Output device").SelectedIndex = 0;

        Assert.Equal([(AudioSource.ThisPc, (AudioDevice?)null)], chosen);
    }

    [Fact]
    public void SyncFrom_MovesTheBoxes_WithoutRaisingAnything()
    {
        using SettingsWindow window = Make();
        int raised = 0;
        window.DeviceChosen += (_, _) => raised++;
        window.Changed += (_, _) => raised++;

        window.SyncFrom(new TraySettings { InputDevice = Headset, OutputDevice = Speakers }, startWithWindows: false);

        Assert.Equal("Headset (ULT WEAR)", Box(window, "Input device").SelectedItem?.ToString());
        Assert.Equal("Speakers", Box(window, "Output device").SelectedItem?.ToString());
        Assert.Equal(0, raised);
    }

    [Fact]
    public void ADeviceChosenInTheTrayMenuThatTheListLacks_IsListed_WhenSettingsIsSynced()
    {
        using SettingsWindow window = Make();
        var gone = new AudioDevice("{in-3}", "Webcam");

        window.SyncFrom(new TraySettings { InputDevice = gone }, startWithWindows: false);

        Assert.Equal("Webcam (not connected)", Box(window, "Input device").SelectedItem?.ToString());
    }

    [Fact]
    public void InSpanish_TheWordsAreSpanish_AndTheChoiceStays()
    {
        using SettingsWindow window = Make(new TraySettings { InputDevice = Headset });
        using IDisposable scope = LanguageScope.Use(UiLanguage.Spanish);

        window.ApplyText();

        ComboBox input = Box(window, "Dispositivo de entrada");
        Assert.Equal("Headset (ULT WEAR)", input.SelectedItem?.ToString());
        Assert.Equal("Predeterminado de Windows", input.Items[0]?.ToString());
        Assert.Equal("Predeterminado de Windows", Box(window, "Dispositivo de salida").Items[0]?.ToString());
        Assert.Contains(TextWalk.Of(window).Select(text => text.Text), text => text == "Sonido");
    }
}
