// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using TrayKey.Audio;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Shell;

namespace TrayKey.Tray.App;

/// <summary>What the app writes to its log about its own doing: the devices each list offered, the tray menu's clicks, the key and BPM shown and the
/// press of a panel notice's link. A beta build's log keeps the details (<see cref="IDiagnosticLog.Verbose"/>); a release's does not, bar what is
/// rare and decisive. Never a track title, an artist or audio.</summary>
internal sealed partial class TrayApplicationContext
{
    private string? lastReadingLogged;
    private DeviceListLog? deviceListLog;

    private DeviceListLog deviceLists => deviceListLog ??= new DeviceListLog(log);

    private void LogMenuClicks()
    {
        if (log.Verbose)
        {
            LogMenuClicks(menu.Menu.Items, string.Empty);
        }
    }

    private void LogSettingsChange(TraySettings before)
    {
        if (!log.Verbose)
        {
            return;
        }

        foreach (string line in SettingsDiff.Describe(before, settings))
        {
            log.Record("settings", line);
        }
    }

    private void LogCaptureStatus(CaptureStatus status)
    {
        if (captureStatus != status)
        {
            log.Detail("capture", $"status: {status.Source}, capturing {status.IsCapturing}, problem {status.Problem}, output {status.Output}, "
                + $"device {status.DeviceName ?? "none"}");
        }
    }

    private void LogDeviceChosen(AudioSource source, AudioDevice? device) =>
        log.Record("app", $"{(source == AudioSource.Microphone ? "input" : "output")} device chosen: {device?.Name ?? "Windows default"}");

    private void LogPanelVisibility() =>
        log.Detail("ui", panel.Visible
            ? $"the panel was shown ({(panel.Pinned ? "pinned" : "unpinned")}, dpi {panel.DeviceDpi})"
            : "the panel was hidden");

    private void LogDisplayChange() =>
        log.Detail("display", $"display settings changed: primary {Screen.PrimaryScreen?.Bounds.Width}x{Screen.PrimaryScreen?.Bounds.Height}, "
            + $"panel dpi {panel.DeviceDpi}, {Screen.AllScreens.Length} screen(s)");

    /// <summary>The devices plugged in, for the tray menu's submenus and Settings' boxes; a beta build's log says what was offered, which is how a
    /// device that is missing from a list is told from one that was never asked for.</summary>
    private IReadOnlyList<AudioDevice> ListDevices(AudioSource source)
    {
        IReadOnlyList<AudioDevice> devices = AudioDevices.Active(source);
        deviceLists.Offered(source, devices);
        return devices;
    }

    /// <summary>A click on each fixed item of the tray menu, in a beta build's log. The two device submenus are made again whenever they open
    /// (their choices are logged as they are made), and the now-playing and recent-track items carry a title, which is never logged.</summary>
    private void LogMenuClicks(ToolStripItemCollection items, string path)
    {
        foreach (ToolStripMenuItem entry in items.OfType<ToolStripMenuItem>())
        {
            if (entry == menu.OutputDevices || entry == menu.InputDevices || entry == menu.Recent || entry == menu.NowPlaying)
            {
                continue;
            }

            if (entry.DropDownItems.Count > 0)
            {
                LogMenuClicks(entry.DropDownItems, $"{path}{entry.Text} > ");
                continue;
            }

            string name = path + entry.Text;
            entry.Click += (_, _) => log.Detail("menu", $"clicked: {name}");
        }
    }

    /// <summary>In a beta build's log: the key and BPM shown, each time one of them changes (not every tick), so a wrong reading can be
    /// placed in time. Names English, like every log line; no title, no artist, no audio.</summary>
    private void LogReading(ListeningReading reading)
    {
        if (!log.Verbose)
        {
            return;
        }

        string settling = reading.Key is { IsSettled: false } ? " (settling)" : string.Empty;
        string shown = $"{reading.State}; key {reading.Key?.Key.Name ?? "none"}{settling}; "
            + $"bpm {(reading.Tempo is { } tempo ? tempo.Bpm.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "none")}";
        if (shown != lastReadingLogged)
        {
            lastReadingLogged = shown;
            log.Record("reading", $"{shown}; key confidence {reading.Key?.Confidence ?? 0:0.00}");
        }
    }

    /// <summary>A link of a panel notice was pressed: said in the log whether or not Windows took the page, since a press that does
    /// nothing on screen is otherwise not to be told from one that never came.</summary>
    private void PressNoticeLink(string what, Func<bool> open)
    {
        log.Record("ui", $"the notice's link to {what} was pressed");
        if (!open())
        {
            log.Record("ui", $"Windows did not open {what}");
        }
    }

    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(log.Folder);
            Process.Start(new ProcessStartInfo(log.Folder) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            trayIcon.Balloon(5000, Strings.Balloon_LogFolderFailedTitle, log.Folder, ToolTipIcon.Error);
        }
    }

    private void CopyDiagnostics() =>
        DiagnosticsCopier.Copy(log, new DiagnosticsCopier.Snapshot(captureStatus, keyMode, keyDetector.Name, paused,
            listener.FollowsMediaSessions, lastReading?.State, listener.Source, listener.InputLevel?.Snapshot().RmsDb,
            settings.AutomaticLightDelay, LightDelays.Effective(settings, listener.Source, captureStatus.Output),
            settings.OutputDevice is not null, settings.InputDevice is not null));

    private PanelNotice? MicrophoneNotice(CaptureProblem problem) =>
        PanelNotices.ForMicrophone(
            problem,
            () => PressNoticeLink("microphone privacy settings", ShellLauncher.TryOpenMicrophonePrivacy),
            () => PressNoticeLink("sound settings", ShellLauncher.TryOpenSoundSettings));
}
