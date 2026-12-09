// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Preferences;

/// <summary>The question asked before every setting Settings shows goes back to how the app came: Windows' own task dialog, owned by the
/// settings window, as the analysis window's question about corrections is.</summary>
internal static class RestoreDefaultsPrompt
{
    /// <summary>True if the person chose to restore; false for Cancel, Esc or closing the dialog.</summary>
    public static bool Ask(IWin32Window owner)
    {
        var restore = new TaskDialogButton(Strings.Settings_RestoreConfirmButton);
        var page = new TaskDialogPage
        {
            Caption = Strings.Settings_RestoreConfirmTitle,
            Heading = Strings.Settings_RestoreConfirmTitle,
            Text = Strings.Settings_RestoreConfirmText,
            Icon = TaskDialogIcon.Warning,
            AllowCancel = true,
            Buttons = { restore, TaskDialogButton.Cancel },
            DefaultButton = TaskDialogButton.Cancel,
        };
        return TaskDialog.ShowDialog(owner, page) == restore;
    }
}
