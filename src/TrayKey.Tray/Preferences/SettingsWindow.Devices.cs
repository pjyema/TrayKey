// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.App;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Preferences;

/// <summary>The Sound card's two boxes: the output and the input device, the same lists as the tray menu's submenus. A choice is raised, never
/// applied here: saving it and moving the capture is the app's, as it is for the tray menu's.</summary>
internal sealed partial class SettingsWindow
{
    private readonly ChoiceBox outputBox = new();
    private readonly ChoiceBox inputBox = new();
    private readonly Func<AudioSource, IReadOnlyList<AudioDevice>> listDevices;      // the devices plugged in now: asked when a box is filled
    private AudioDevice? outputChosen;      // the choice in force, null for Windows' default
    private AudioDevice? inputChosen;

    /// <summary>Which devices the app listens to: the tray menu's two submenus, here too, since Settings is where a person looks.</summary>
    private void AddSoundCard(Font strong)
    {
        Card sound = AddSection(() => Strings.Settings_SectionSound, strong);
        AddRow(sound, outputBox, () => Strings.Settings_OutputDevice, () => Strings.Settings_OutputDeviceNote);
        AddRow(sound, inputBox, () => Strings.Settings_InputDevice, () => Strings.Settings_InputDeviceNote);
        Bind(() =>
        {
            outputBox.AccessibleName = Strings.Settings_OutputDevice;
            inputBox.AccessibleName = Strings.Settings_InputDevice;
        });
    }

    private void WireDeviceBoxes()
    {
        outputBox.SelectedIndexChanged += (_, _) => DeviceBoxChanged(outputBox, AudioSource.ThisPc);
        inputBox.SelectedIndexChanged += (_, _) => DeviceBoxChanged(inputBox, AudioSource.Microphone);
        outputBox.DropDown += (_, _) => RefreshDevices(outputBox, AudioSource.ThisPc, outputChosen);
        inputBox.DropDown += (_, _) => RefreshDevices(inputBox, AudioSource.Microphone, inputChosen);
    }

    /// <summary>The lists again, in the words of the language the app speaks now.</summary>
    private void FillDeviceBoxes()
    {
        RefreshDevices(outputBox, AudioSource.ThisPc, outputChosen, force: true);
        RefreshDevices(inputBox, AudioSource.Microphone, inputChosen, force: true);
    }

    private void SelectDevices(TraySettings settings)
    {
        (outputChosen, inputChosen) = (settings.OutputDevice, settings.InputDevice);
        SelectDevice(outputBox, AudioSource.ThisPc, outputChosen);
        SelectDevice(inputBox, AudioSource.Microphone, inputChosen);
    }

    /// <summary>The person chose a device in one of the two sound boxes: the source it is for and the device, or <c>null</c> for Windows' default.
    /// The window changes no setting itself, since moving the capture is the app's to do, as it is for the tray menu's choice.</summary>
    public event EventHandler<DeviceChoice>? DeviceChosen;

    /// <summary>Makes the box list what the tray menu's submenu lists: Windows' default, the devices plugged in now, and the choice if it is not
    /// plugged in. Nothing is done when the list is what it was (the box is asked on opening, and a list made again under an open box
    /// flickers), unless <paramref name="force"/> says the words changed. What is refilled is not the person choosing: nothing is raised.</summary>
    private void RefreshDevices(ComboBox box, AudioSource source, AudioDevice? chosen, bool force = false)
    {
        IReadOnlyList<DeviceEntry> entries = DeviceEntry.For(listDevices(source), chosen);
        if (!force && box.Items.Count == entries.Count
            && entries.Select((entry, index) => box.Items[index] is DeviceChoice choice && choice.Entry == entry).All(same => same))
        {
            return;
        }

        bool wasSyncing = syncing;
        syncing = true;
        try
        {
            box.Items.Clear();
            foreach (DeviceEntry entry in entries)
            {
                box.Items.Add(new DeviceChoice(source, entry));
            }

            box.SelectedItem = box.Items.Cast<DeviceChoice>().FirstOrDefault(choice => choice.Entry.Checked);
        }
        finally
        {
            syncing = wasSyncing;
        }
    }

    /// <summary>Shows <paramref name="chosen"/> as the choice. The list is made again only if it lacks that device (chosen in the tray menu after
    /// it was plugged in), never under a box that is raising its own change.</summary>
    private void SelectDevice(ComboBox box, AudioSource source, AudioDevice? chosen)
    {
        DeviceChoice? found = box.Items.Cast<DeviceChoice>().FirstOrDefault(choice => choice.Entry.Device?.Id == chosen?.Id);
        if (found is null)
        {
            RefreshDevices(box, source, chosen, force: true);
            return;
        }

        if (!ReferenceEquals(box.SelectedItem, found))
        {
            box.SelectedItem = found;
        }
    }

    private void DeviceBoxChanged(ComboBox box, AudioSource source)
    {
        if (!syncing && box.SelectedItem is DeviceChoice choice)
        {
            DeviceChosen?.Invoke(this, new DeviceChoice(source, choice.Entry));
        }
    }

    /// <summary>The devices are asked again when the window is brought forward, since one may have been plugged in while it was behind.</summary>
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        RefreshDevices(outputBox, AudioSource.ThisPc, outputChosen);
        RefreshDevices(inputBox, AudioSource.Microphone, inputChosen);
    }

    /// <summary>One line of a device box: the source it is for and the <see cref="DeviceEntry"/> (the device or Windows' default, the words
    /// and whether it is the choice in force). It is also what <see cref="DeviceChosen"/> carries.</summary>
    internal sealed record DeviceChoice(AudioSource Source, DeviceEntry Entry)
    {
        public AudioDevice? Device => Entry.Device;

        public override string ToString() => Entry.Text;
    }
}
