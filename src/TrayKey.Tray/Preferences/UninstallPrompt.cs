// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Preferences;

/// <summary>The question asked before the uninstaller starts: Windows' own task dialog, owned by the settings window.</summary>
internal static class UninstallPrompt
{
    /// <summary>True if the person chose to uninstall; false for Cancel, Esc or closing the dialog.</summary>
    public static bool Ask(IWin32Window owner)
    {
        var uninstall = new TaskDialogButton(Strings.Settings_UninstallConfirmButton);
        var page = new TaskDialogPage
        {
            Caption = Strings.Settings_UninstallConfirmTitle,
            Heading = Strings.Settings_UninstallConfirmTitle,
            Text = Words.Format(Strings.Settings_UninstallConfirmText, DisplayText.AppName),
            Icon = TaskDialogIcon.Warning,
            AllowCancel = true,
            Buttons = { uninstall, TaskDialogButton.Cancel },
            DefaultButton = TaskDialogButton.Cancel,
        };
        return TaskDialog.ShowDialog(owner, page) == uninstall;
    }
}
