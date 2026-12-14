// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.Animation;
using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.App;

/// <summary>The handful of preferences worth remembering; <see cref="SettingsStore"/> reads and writes them. The defaults are what a person who has
/// never opened a setting gets, and what an existing user gets for any setting added after they last ran the app: adding one must never
/// change how it already behaves.</summary>
internal sealed record TraySettings
{
    /// <summary>The layout of the file. Bump it when a field changes meaning and migrate the old file in <see cref="SettingsStore"/>; adding a
    /// field with a default needs no bump. 4 means the panel hotkey has a default (<see cref="DefaultPanelHotkey"/>), so a version-4
    /// file's <c>null</c> is a choice; before it, <c>null</c> only meant none had been set.</summary>
    public const int CurrentVersion = 4;

    /// <summary>Win+Shift+K: what shows or hides the panel until the person chooses another. Ctrl+Alt+K would take AltGr+K away from the 44 keyboard
    /// layouts that type a letter with it; Ctrl+Shift+K and Alt+Shift+K are taken inside common apps; Win+K and Win+Alt+K are Windows'
    /// own. Win+Shift+K is none of those, and has the hand shape of Win+Shift+S (docs/research/on-purpose.md, "The default hotkey").</summary>
    public static readonly Hotkey DefaultPanelHotkey = new(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K);

    public int Version { get; init; } = CurrentVersion;

    /// <summary>Whether the panel is pinned in this run. Saved with the rest, but a start does not take it up
    /// (<see cref="LaunchRules.AtStart"/>).</summary>
    public bool PanelPinned { get; init; }

    /// <summary>Where the person put the pinned panel: its top-left corner in virtual-screen pixels, or <c>null</c> for near the tray.
    /// Unpinning clears the place, and so does a start.</summary>
    public Point? PinnedPlace { get; init; }

    public bool ShowPanelOnStart { get; init; }

    public BpmRange BpmRange { get; init; } = BpmRange.Auto;

    /// <summary>How keys are written: short musical names such as Am (the default), the Camelot wheel, or Open Key. Only the screen and
    /// the clipboard change; detection, logs and the eval files keep S-KEY's own names.</summary>
    public KeyNotationStyle Notation { get; init; } = KeyNotationStyle.Musical;

    /// <summary>Whether the black keys are written with sharps, with flats, or the conventional spelling of each key (the default). Text only:
    /// codes on the Camelot and Open Key wheels and every reading stay as they are.</summary>
    public Accidentals Accidentals { get; init; } = Accidentals.Automatic;

    /// <summary>The language of the app's words, by its tag ("en", "es": <see cref="UiLanguage.Supported"/>), or <c>null</c> to follow Windows'
    /// display language. Key codes and the note letters do not change with it, and neither do the log or the settings file.</summary>
    public string? Language { get; init; }

    /// <summary>Whether the panel says how sure the key is ("Confident", "Fairly sure"). Off for people who only want the answer.</summary>
    public bool ShowCertainty { get; init; } = true;

    /// <summary>Whether the panel has the notes view. It asks for a little extra analysis, and only while the panel is on screen, so a
    /// person who does not use it can turn it off and pay nothing.</summary>
    public bool ShowNotes { get; init; } = true;

    /// <summary>Whether the key and the notes move while the panel is open and music plays (on by default; the bars ease instead of jumping). It
    /// costs a few percent of one processor core in that state and nothing otherwise. Windows' own <i>Animation effects</i> switch turns
    /// motion off too (<see cref="MotionPreference"/>), whatever this says.</summary>
    public bool AnimatePanel { get; init; } = true;

    /// <summary>What the key tile's light follows (<see cref="LightFollows"/>). It moves only when the panel is open, music plays and
    /// motion is allowed, so it is off with <see cref="AnimatePanel"/> and with Windows' <i>Animation effects</i>, whatever this says.</summary>
    public LightFollows LightFollows { get; init; } = LightFollows.Beat;

    /// <summary>The longest <see cref="LightDelayMilliseconds"/> and its step, in milliseconds.</summary>
    public const int LightDelayMaximum = 300;

    public const int LightDelayStep = 50;

    /// <summary>How long the light is held back when the person has chosen a delay (<see cref="AutomaticLightDelay"/> off), in milliseconds, 0 to 300
    /// in steps of 50: the device's own delay (Bluetooth headphones play the sound 0.1-0.3 s after the app hears it) is one no program can see.
    /// What the light is held back by is <see cref="LightDelays.Effective"/>.</summary>
    public int LightDelayMilliseconds { get; init; }

    /// <summary>Whether the app chooses the light's delay: <see cref="LightDelays.AutomaticBluetoothMilliseconds"/> for a Bluetooth output, none for
    /// a wired or built-in one, and never any while listening through the microphone (on by default; a file from before it, with a delay
    /// the person chose, keeps that delay).</summary>
    public bool AutomaticLightDelay { get; init; } = true;

    /// <summary>How loud the song plays in the analysis window, 0 to 100. Muting is not remembered: a new run starts with the sound on.</summary>
    public int PlaybackVolume { get; init; } = 100;

    /// <summary>Whether the app looks for a newer version by itself (about a minute after it starts, then at most once a day). It does nothing at
    /// all unless the optional update component is installed (<c>TrayKey.Updates.dll</c> beside the app): a copy without it never reads this
    /// and has no setting for it. On by default, because installing the component is the choice.</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>When the last look for a newer version was made, successful or not, so that a restart does not ask again within a day.</summary>
    public DateTimeOffset? LastUpdateCheck { get; init; }

    /// <summary>The newest version the person has been told about, so that each version is announced once, whatever the number of starts.</summary>
    public string? AnnouncedUpdateVersion { get; init; }

    /// <summary>The version the person chose to skip: an automatic look says nothing of it and the tray menu does not offer it, but a look they ask
    /// for still does. A later version is a different one and is offered as usual.</summary>
    public string? SkippedUpdateVersion { get; init; }

    /// <summary>The version whose setup program was started by this app just before it quit, until the next start finds out whether it came up as
    /// that version. The app cannot read Setup's exit code (it has ended), so what runs next is the answer.</summary>
    public string? PendingUpdateVersion { get; init; }

    /// <summary>Whether the first-run welcome has been shown. A settings file from before this field existed means the app has run here
    /// already, so it counts as shown: an upgrade does not greet anyone as a stranger.</summary>
    public bool FirstRunDone { get; init; }

    /// <summary>Shows or hides the panel from any app. Starts as <see cref="DefaultPanelHotkey"/>; <c>null</c> is the person having
    /// removed it (<see cref="SettingsStore"/> gives an older file's <c>null</c> the default, once).</summary>
    public Hotkey? PanelHotkey { get; init; } = DefaultPanelHotkey;

    /// <summary>Copies the key and BPM to the clipboard from any app. <c>null</c>: no hotkey.</summary>
    public Hotkey? CopyHotkey { get; init; }

    /// <summary>The output device the person chose to hear this PC's sound from, or <c>null</c> to follow Windows' default output as it changes.
    /// A chosen device that is not plugged in is replaced by the default until it is back; the choice is kept.</summary>
    public AudioDevice? OutputDevice { get; init; }

    /// <summary>The microphone the person chose, or <c>null</c> to follow Windows' default input as it changes. Kept the way
    /// <see cref="OutputDevice"/> is.</summary>
    public AudioDevice? InputDevice { get; init; }
}
