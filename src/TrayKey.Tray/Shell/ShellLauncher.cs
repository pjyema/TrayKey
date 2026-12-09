// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using TrayKey.Core.Updates;

namespace TrayKey.Tray.Shell;

/// <summary>Asks the Windows shell to open something on the person's behalf: Windows' own settings pages, and, for the one thing that has a page on
/// the web, the browser. The app itself makes no connection in either case.</summary>
internal static class ShellLauncher
{
    /// <summary>Where each open and its outcome are written: the app sets it once at start. What is opened is a Windows settings page or a
    /// release page of this project, never anything the person is listening to.</summary>
    public static IDiagnosticLog Diagnostics { get; set; } = NullDiagnosticLog.Instance;

    private const string TaskbarSettings = "ms-settings:taskbar";
    private const string MicrophonePrivacy = "ms-settings:privacy-microphone";
    private const string SoundSettings = "ms-settings:sound";

    /// <summary>Opens Windows' taskbar settings. A fixed address handled by the shell itself: this takes no text from anywhere.</summary>
    /// <returns>Whether the shell took it.</returns>
    public static bool TryOpenTaskbarSettings() => TryOpen(TaskbarSettings);

    /// <summary>Opens Windows' microphone privacy settings, where an app is allowed to use the microphone. Fixed, like the taskbar's.</summary>
    public static bool TryOpenMicrophonePrivacy() => TryOpen(MicrophonePrivacy);

    /// <summary>Opens Windows' sound settings, where the microphones are chosen and unmuted. Fixed, like the taskbar's.</summary>
    public static bool TryOpenSoundSettings() => TryOpen(SoundSettings);

    /// <summary>Opens a release page of this project on GitHub in the browser. The address is checked, whatever its source: anything that is not a
    /// release page under github.com/pjyema/TrayKey is refused (<see cref="ReleaseLinks.IsReleasePage"/>).</summary>
    /// <returns>Whether the shell took it.</returns>
    public static bool TryOpenReleasePage(Uri? address) => address is not null && ReleaseLinks.IsReleasePage(address) && TryOpen(address.AbsoluteUri);

    private static bool TryOpen(string address)
    {
        try
        {
            using Process? started = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
            Diagnostics.Record("shell", $"asked Windows to open {address}; it took it");
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            Diagnostics.Record("shell", $"asked Windows to open {address}; it refused", exception);
            return false;
        }
    }
}
