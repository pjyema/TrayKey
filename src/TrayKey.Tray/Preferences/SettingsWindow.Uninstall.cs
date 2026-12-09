// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Preferences;

/// <summary>The Uninstall button's work, kept apart so the window's file stays within the style limit.</summary>
internal sealed partial class SettingsWindow
{
    /// <summary>Raised once the uninstall program has started: the app must end, since the uninstaller waits for it to close.</summary>
    public event EventHandler? UninstallRequested;

    /// <summary>Asks whether to uninstall; a test says what the person answers.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, bool> ConfirmUninstall { get; set; } = UninstallPrompt.Ask;

    /// <summary>Starts the uninstall program at the path given; a test never starts a real one.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool> StartUninstaller { get; set; } = StartProgram;

    private static bool StartProgram(string path)
    {
        try
        {
            using Process? started = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return started is not null;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            return false;
        }
    }

    /// <summary>Asks, then starts the installer's uninstall program and lets the tray end; the uninstaller's own pages do the rest, including the
    /// question about keeping the settings.</summary>
    private void Uninstall()
    {
        if (uninstallerPath is not { } path || !ConfirmUninstall(this))
        {
            return;
        }

        if (StartUninstaller(path))
        {
            UninstallRequested?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            ShowHotkeyLine(HotkeyLine.Problem, Words.Format(Strings.Settings_UninstallFailed, path));
        }
    }
}
