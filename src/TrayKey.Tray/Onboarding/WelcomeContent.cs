// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Onboarding;

/// <summary>The welcome's words, written once so the window shows them and the tests read them (<see cref="PanelNotices"/> does the same for the
/// panel). Four pages, each with a headline that carries its point alone, in the house style: sentence case, no exclamation marks, "key
/// model" and nothing else. The words are read when asked for, in the language the app speaks then; what depends on
/// <see cref="WelcomeFacts"/> is made by <see cref="For"/>, so a change of language makes it again.</summary>
internal sealed class WelcomeContent
{
    public const int PageCount = 4;

    public static string Title => Words.Format(Strings.Welcome_Title, DisplayText.AppName);

    public static string Intro => Strings.Welcome_Intro;

    public static string NothingPlaying => Strings.Welcome_NothingPlaying;

    public static string Listening => Strings.Welcome_Listening;

    public static string TrayBody => Strings.Welcome_TrayBody;

    public static string TrayHint => Strings.Welcome_TrayHint;

    public static string OpenTaskbarSettings => Strings.Welcome_OpenTaskbarSettings;

    public static string TaskbarSettingsRefused => Strings.Welcome_TaskbarSettingsRefused;

    public static string WriteKeysAs => Strings.Welcome_WriteKeysAs;

    public static string StartWithWindows => Strings.Welcome_StartWithWindows;

    public static string ChoicesNote => Strings.Welcome_ChoicesNote;

    private WelcomeContent(WelcomeFacts facts)
    {
        Headlines = [Strings.Welcome_Headline1, Strings.Welcome_Headline2, Strings.Welcome_Headline3, Strings.Welcome_Headline4];

        ModelMissing = facts.KeyModelPresent ? null : Strings.Welcome_ModelMissing;
        Privacy = facts.ChecksForUpdates ? Strings.Welcome_PrivacyWithUpdates : Strings.Welcome_Privacy;

        if (facts.PanelHotkey is { } panel)
        {
            TryIt = Words.Format(Strings.Welcome_TryItPanelHotkey, HotkeyText.Display(panel));
            TriedIt = Words.Format(Strings.Welcome_TriedItPanelHotkey, HotkeyText.Display(panel));
        }
        else
        {
            TryIt = Strings.Welcome_TryItIcon;
            TriedIt = Strings.Welcome_TriedItIcon;
            ChooseAShortcut = new WelcomeLine(Strings.Welcome_ChooseAShortcut, Strings.Welcome_SettingsLink);
        }

        List<ShortcutRow> rows = [];
        if (facts.PanelHotkey is { } held)
        {
            rows.Add(new ShortcutRow(HotkeyText.Display(held), Strings.Welcome_RowPanelHotkeyWhat));
        }

        rows.Add(new ShortcutRow(Strings.Welcome_RowClickIconHow, Strings.Welcome_RowClickIconWhat));
        rows.Add(new ShortcutRow(Strings.Welcome_RowRightClickHow, Strings.Welcome_RowRightClickWhat));
        rows.Add(new ShortcutRow(Strings.Welcome_RowRecentHow, Strings.Welcome_RowRecentWhat));
        rows.Add(facts.CopyHotkey is { } copy
            ? new ShortcutRow(HotkeyText.Display(copy), Strings.Welcome_RowCopyWhat)
            : new ShortcutRow(Strings.Hotkey_NotSet, Strings.Welcome_RowCopyNotSetWhat, Strings.Welcome_SettingsLink));
        Shortcuts = rows;
    }

    public static WelcomeContent For(WelcomeFacts facts) => new(facts);

    public IReadOnlyList<string> Headlines { get; }

    public string? ModelMissing { get; }

    /// <summary>What leaves the PC: nothing, unless this copy can ask for updates.</summary>
    public string Privacy { get; }

    public string TryIt { get; }

    public string TriedIt { get; }

    public WelcomeLine? ChooseAShortcut { get; }

    public IReadOnlyList<ShortcutRow> Shortcuts { get; }
}
