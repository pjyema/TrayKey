// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.App;
using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Shell;

/// <summary>The tray icon's menu: its items, the words on them, and Windows 11's look. The items are made once and their words are set by
/// <see cref="ApplyText"/>, which is also what a change of language calls, so nothing is rebuilt and no check mark is lost.</summary>
internal sealed class TrayContextMenu : IDisposable
{
    private readonly Dictionary<BpmRange, ToolStripMenuItem> ranges = [];
    private readonly ToolStripMenuItem bpmRangeMenu = new();
    private readonly ToolStripMenuItem analyseItem;
    private readonly ToolStripMenuItem folderItem;
    private readonly ToolStripMenuItem settingsItem;
    private readonly ToolStripMenuItem? checkForUpdatesItem;
    private readonly ToolStripMenuItem? installUpdateItem;
    private readonly ToolStripMenuItem openLogItem;
    private readonly ToolStripMenuItem diagnosticsItem;
    private readonly ToolStripMenuItem quitItem;
    private readonly ToolStripMenuItem? basicKeyItem;
    private readonly DeviceMenu outputDevices;
    private readonly DeviceMenu inputDevices;

    public TrayContextMenu(TrayMenuActions actions, bool keyModelMissing, TraySettings settings, bool startsWithWindows)
    {
        outputDevices = new DeviceMenu(AudioSource.ThisPc, actions.ListDevices, actions.ChooseDevice, settings.OutputDevice);
        inputDevices = new DeviceMenu(AudioSource.Microphone, actions.ListDevices, actions.ChooseDevice, settings.InputDevice);
        Summary = new ToolStripMenuItem { Enabled = false };
        NowPlaying = new ToolStripMenuItem { Enabled = false, Visible = false };
        ShowPanel = new ToolStripMenuItem(null, null, (_, _) => actions.ShowPanel());
        Pin = new ToolStripMenuItem(null, null, (_, _) => actions.TogglePinned()) { Checked = settings.PanelPinned };
        Copy = new ToolStripMenuItem(null, null, (_, _) => actions.CopyKeyAndBpm());
        Recent = new ToolStripMenuItem { Enabled = false };
        Pause = new ToolStripMenuItem(null, null, async (_, _) => await actions.TogglePause());
        Microphone = new ToolStripMenuItem(null, null, async (_, _) => await actions.ToggleMicrophone());
        Startup = new ToolStripMenuItem(null, null, (_, _) => actions.ToggleStartup()) { Checked = startsWithWindows };
        analyseItem = new ToolStripMenuItem(null, null, (_, _) => actions.AnalyseSong());
        folderItem = new ToolStripMenuItem(null, null, (_, _) => actions.AnalyseFolder());
        settingsItem = new ToolStripMenuItem(null, null, (_, _) => actions.OpenSettings());
        openLogItem = new ToolStripMenuItem(null, null, (_, _) => actions.OpenLogFolder());
        diagnosticsItem = new ToolStripMenuItem(null, null, (_, _) => actions.CopyDiagnostics());
        quitItem = new ToolStripMenuItem(null, null, async (_, _) => await actions.Quit());

        foreach (BpmRange range in Enum.GetValues<BpmRange>())
        {
            var item = new ToolStripMenuItem(null, null, (_, _) => actions.ChooseBpmRange(range)) { Checked = range == settings.BpmRange };
            ranges[range] = item;
            bpmRangeMenu.DropDownItems.Add(item);
        }

        Menu = new ContextMenuStrip();
        Menu.Items.AddRange(
        [
            Summary,
            NowPlaying,
            new ToolStripSeparator(),
            ShowPanel,
            Pin,
            Copy,
            Recent,
            bpmRangeMenu,
            new ToolStripSeparator(),
            Pause,
            Microphone,
            outputDevices.Item,
            inputDevices.Item,
            Startup,
            analyseItem,
            folderItem,
            settingsItem,
            new ToolStripSeparator(),
            openLogItem,
            diagnosticsItem,
            new ToolStripSeparator(),
            quitItem,
        ]);

        // Only with the optional update component: a copy without it has neither item.
        if (actions.CheckForUpdates is { } checkForUpdates)
        {
            checkForUpdatesItem = new ToolStripMenuItem(null, null, (_, _) => checkForUpdates());
            installUpdateItem = new ToolStripMenuItem(null, null, (_, _) => actions.InstallUpdate?.Invoke()) { Visible = false };
            int after = Menu.Items.IndexOf(settingsItem) + 1;
            Menu.Items.Insert(after, checkForUpdatesItem);
            Menu.Items.Insert(after + 1, installUpdateItem);
        }

        if (keyModelMissing)
        {
            basicKeyItem = new ToolStripMenuItem { Enabled = false };
            Menu.Items.Insert(1, basicKeyItem);
        }

        TrayMenu.Style(Menu);
        Menu.Opening += (_, _) => RefreshDevices();
        TrayMenu.Style(bpmRangeMenu.DropDown);
        TrayMenu.Style(Recent.DropDown);
        foreach (ToolStripItem item in Menu.Items.Cast<ToolStripItem>().Concat(bpmRangeMenu.DropDownItems.Cast<ToolStripItem>()))
        {
            TrayMenu.Roomy(item);
        }

        ApplyText(paused: false);
        Summary.Text = Strings.Menu_NothingPlaying;
    }

    public ContextMenuStrip Menu { get; }

    /// <summary>The first line, greyed: the same words as the tray icon's tooltip. The app sets its text with each reading.</summary>
    public ToolStripMenuItem Summary { get; }

    /// <summary>The track the media player says is playing, greyed, shown only while there is one. The app sets its text.</summary>
    public ToolStripMenuItem NowPlaying { get; }

    public ToolStripMenuItem ShowPanel { get; }

    public ToolStripMenuItem Pin { get; }

    public ToolStripMenuItem Copy { get; }

    public ToolStripMenuItem Recent { get; }

    public ToolStripMenuItem Pause { get; }

    /// <summary>Checked while the app listens through the microphone. The app sets the check; the item only asks.</summary>
    public ToolStripMenuItem Microphone { get; }

    /// <summary>The submenu of output devices, to hear this PC's sound from.</summary>
    public ToolStripMenuItem OutputDevices => outputDevices.Item;

    /// <summary>The submenu of input devices, to hear the room with.</summary>
    public ToolStripMenuItem InputDevices => inputDevices.Item;

    public ToolStripMenuItem Startup { get; }

    /// <summary>Looks for a newer version; <c>null</c> in a copy without the update component.</summary>
    public ToolStripMenuItem? CheckForUpdates => checkForUpdatesItem;

    /// <summary>Offers to install the newer version, visible only while one is known; <c>null</c> in a copy without the update component.</summary>
    public ToolStripMenuItem? InstallUpdate => installUpdateItem;

    /// <summary>Shows the item that offers to install <paramref name="version"/>, or hides it when there is none (<c>null</c>).</summary>
    public void ShowAvailableUpdate(string? version)
    {
        availableVersion = version;
        ShowInstallUpdateItem();
    }

    private string? availableVersion;

    private void ShowInstallUpdateItem()
    {
        if (installUpdateItem is null)
        {
            return;
        }

        installUpdateItem.Visible = availableVersion is not null;
        installUpdateItem.Text = availableVersion is null ? string.Empty : Words.Format(Strings.Menu_InstallUpdate, availableVersion);
    }

    /// <summary>Asks for a song and opens the window that analyses it whole.</summary>
    public ToolStripMenuItem AnalyseSong => analyseItem;

    /// <summary>Asks for a folder and opens the window that analyses its songs. Greyed with <see cref="AnalyseSong"/>.</summary>
    public ToolStripMenuItem AnalyseFolder => folderItem;

    /// <summary>Whether this copy has the song analyser. Without it (setup left it out) the item stays in its place, greyed, and says so, as
    /// the item for a missing key model does; the words follow the language like the rest.</summary>
    public bool AnalyserInstalled
    {
        get => analyserInstalled;
        set
        {
            analyserInstalled = value;
            ShowAnalyseItem();
        }
    }

    private bool analyserInstalled = true;

    private void ShowAnalyseItem()
    {
        analyseItem.Text = analyserInstalled ? Strings.Menu_AnalyseSong : Strings.Menu_AnalyseSongMissing;
        analyseItem.Enabled = analyserInstalled;
        folderItem.Text = analyserInstalled ? Strings.Menu_AnalyseFolder : Strings.Menu_AnalyseFolderMissing;
        folderItem.Enabled = analyserInstalled;
    }

    /// <summary>Puts every item's words in the language the app speaks now: the ones that never change, the BPM ranges and the pause
    /// item's either state. What a reading sets is the app's to set again.</summary>
    public void ApplyText(bool paused)
    {
        ShowPanel.Text = Strings.Menu_ShowPanel;
        Pin.Text = Strings.Menu_KeepPanelOnTop;
        Copy.Text = Strings.Menu_CopyKeyAndBpm;
        Recent.Text = Strings.Menu_RecentTracks;
        bpmRangeMenu.Text = Strings.Menu_BpmRange;
        foreach ((BpmRange range, ToolStripMenuItem item) in ranges)
        {
            item.Text = DisplayText.RangeLabel(range);
        }

        Microphone.Text = Strings.Menu_Microphone;
        outputDevices.ApplyText();
        inputDevices.ApplyText();
        Startup.Text = Strings.Menu_StartWithWindows;
        ShowAnalyseItem();
        settingsItem.Text = Strings.Menu_Settings;
        checkForUpdatesItem?.Text = Strings.Menu_CheckForUpdates;
        ShowInstallUpdateItem();
        openLogItem.Text = Strings.Menu_OpenLogFolder;
        diagnosticsItem.Text = Strings.Menu_CopyDiagnostics;
        quitItem.Text = Strings.Menu_Quit;
        basicKeyItem?.Text = Strings.Menu_BasicKeyDetection;
        ShowPaused(paused);
    }

    public void ShowMicrophone(bool on) => Microphone.Checked = on;

    /// <summary>Asks Windows which devices are plugged in and lists them in the two device submenus. The menu does it each time it opens, so the
    /// lists are never older than the click that opened it.</summary>
    public void RefreshDevices()
    {
        outputDevices.Refresh();
        inputDevices.Refresh();
    }

    /// <summary>Remembers the devices the person chose (<c>null</c>: Windows' default); the submenus show them when the menu next opens.</summary>
    public void ShowDevices(AudioDevice? output, AudioDevice? input)
    {
        outputDevices.ShowChosen(output);
        inputDevices.ShowChosen(input);
    }

    public void ShowPaused(bool paused) => Pause.Text = paused ? Strings.Menu_ResumeListening : Strings.Menu_PauseListening;

    public void Dispose() => Menu.Dispose();

    /// <summary>What is registered is written beside its menu item, the way a shortcut is; <paramref name="held"/> gives the combination
    /// an action holds with Windows now, or <c>null</c>.</summary>
    public void ShowHotkeys(Func<HotkeyAction, Hotkey?> held)
    {
        foreach ((ToolStripMenuItem item, HotkeyAction action) in new[] { (ShowPanel, HotkeyAction.TogglePanel), (Copy, HotkeyAction.CopyKeyAndBpm) })
        {
            Hotkey? hotkey = held(action);
            item.ShortcutKeyDisplayString = hotkey is { } shown ? HotkeyText.Display(shown) : null;
            item.ShowShortcutKeys = hotkey is not null;
        }
    }

    public void ShowRange(BpmRange range)
    {
        foreach ((BpmRange item, ToolStripMenuItem menuItem) in ranges)
        {
            menuItem.Checked = item == range;
        }
    }
}
