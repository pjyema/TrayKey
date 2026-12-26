// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Platform;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Tools;
using TrayKey.Tray.Updating;

// Keeps this assembly's imports off the app's folder in a framework-dependent build, and satisfies CA5392.
// A self-contained build needs the resolver at the top of Main as well: see there.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace TrayKey.Tray;

internal static class Program
{
    // Per sign-in session rather than global, so two people signed in to one machine can each run it.
    private const string SingleInstanceName = @"Local\TrayKey.SingleInstance";

    // Windows can take several seconds to finish a crashed process (it writes a dump first), and a full dump takes longer.
    private static readonly TimeSpan RestartWait = TimeSpan.FromSeconds(30);

    private static readonly long StartedAt = Stopwatch.GetTimestamp();

    [STAThread]
    private static int Main(string[] args)
    {
        // Every DLL the app imports is Windows' own, so each is loaded by its full System32 path before anything here calls one (see
        // SystemLibraries for why the search-path attribute above is not enough on its own).
        SystemLibraries.Register();
        string? hardeningProblem = ProcessHardening.DisableTimerExceptionSuppression();

        if (args is ["--self-test"])
        {
            ApplicationConfiguration.Initialize();
            return SelfTest.Run(Console.Out);
        }

        // Development tool: `TrayKey.exe --snapshots <folder> --theme light|dark|high-contrast [--language en|es|qps-ploc]` writes the
        // UI as PNGs.
        if (args is ["--snapshots", var folder, "--theme", var theme, .. var snapshotOptions] && theme is "light" or "dark" or "high-contrast")
        {
            return RunTool(() => RunSnapshots(folder, theme, snapshotOptions));
        }

        // Development tool: `TrayKey.exe --motion <folder> --theme light|dark|high-contrast [--seconds 40] [--no-light] [--frames
        // compositor|dwmflush] [--cap 60] [--language en|es|qps-ploc]` measures the panel in motion and writes 60 frames of it.
        if (args is ["--motion", var motionFolder, "--theme", var motionTheme, .. var motionOptions]
            && motionTheme is "light" or "dark" or "high-contrast")
        {
            return RunTool(() => RunMotion(motionFolder, motionTheme, motionOptions));
        }

        // Development tool: `TrayKey.exe --opening <folder> --theme light|dark|high-contrast [--language en|es|qps-ploc]` films how the
        // panel, Settings and the welcome open and reports the pictures that show something that is not the window.
        if (args is ["--opening", var openingFolder, "--theme", var openingTheme, .. var openingOptions]
            && openingTheme is "light" or "dark" or "high-contrast")
        {
            return RunTool(() => RunOpening(openingFolder, openingTheme, openingOptions));
        }

        // The words are in the person's language before anything is shown, the box below included: the one they chose in Settings, else
        // Windows' display language, else English. The settings are read again by the tray; reading them is cheap and never fails.
        UiLanguage.Apply(UiLanguage.Resolve(SettingsStore.Default.Load().Language, WindowsLanguages.Read()));

        // A second copy would capture the same audio and fight over the tray; say so and leave. A copy started because the last one crashed
        // waits for it to be gone instead (Windows is still closing that process), and leaves quietly if it never is: the box would be false.
        bool afterCrash = args is [CrashPolicy.RestartArgument];
        string? songToOpen = FileOpenRequest.TryParse(args, out string? asked) && FileOpenRequest.IsAcceptable(asked!) ? asked : null;
        // Development switch, beta builds only: `--update-from <folder>` reads updates from a folder of release files, to try a whole update in
        // a disposable Windows without publishing a release. A release build does not know it.
        string? updateFolder = UpdateSource.TryRead(args, AppVersion.IsBeta, out string folderOfUpdates) ? folderOfUpdates : null;
        using SingleInstanceGate? instance = SingleInstanceGate.TryEnter(SingleInstanceName, afterCrash ? RestartWait : TimeSpan.Zero);
        if (instance is null)
        {
            // Started with a song while the tray runs: hand the song to it (it opens the window in front) rather than start a second tray.
            if (songToOpen is not null && FileOpenForwarder.TrySend(FileOpenWindow.Caption, songToOpen))
            {
                return 0;
            }

            if (!afterCrash)
            {
                MessageBox.Show(
                    Strings.Dialog_AlreadyRunning,
                    DisplayText.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }

            return 1;
        }

        // Local only, and small: two files of at most 256 KB. A beta build writes more (what was chosen, what was shown), so a problem on a
        // tester's machine can be explained afterwards: two files of at most 1 MB.
        bool beta = AppVersion.IsBeta;
        var log = new RollingFileLog(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DisplayText.AppName, "logs"),
            maxFileBytes: beta ? 1024 * 1024 : 256 * 1024, verbose: beta);
        if (beta)
        {
            log.Record("app", $"beta build {AppVersion.Full}: the log keeps details too");
        }

        if (hardeningProblem is not null)
        {
            log.Record("app", hardeningProblem);
        }

        if (afterCrash)
        {
            log.Record("app", "restarted after a crash");
        }

        using var nativeRestart = new NativeCrashRestart(afterCrash);
        CrashPolicy.NativeRestart = nativeRestart;

        ApplicationConfiguration.Initialize();
        FollowSystemColours(SystemColorMode.System);

        // WinForms carries on after an error on the UI thread, so a second copy there would fight this one over the audio: only the dialog.
        Application.ThreadException += (_, e) => ReportCrash(e.Exception, log, processEnds: false, afterCrash);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportCrash(e.ExceptionObject as Exception, log, e.IsTerminating, afterCrash);

        using var context = new TrayApplicationContext(log, songToOpen, updateFolder);
        Application.Run(context);
        return 0;
    }

    /// <summary>Runs a developer tool that photographs the screen. A screen that is locked or switched off cannot be photographed: that is
    /// said in one line and the exit code is 3, where the tool used to end in a crash.</summary>
    private static int RunTool(Func<int> tool)
    {
        try
        {
            return tool();
        }
        catch (ScreenUnavailableException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }
    }

    private static int RunSnapshots(string folder, string theme, string[] options)
    {
        // The pictures are English unless asked otherwise, whatever this machine's language is, so they can be compared. "--only analysis"
        // photographs just the analysis window's states, "--only updates" just what the update check adds: a change needs no sheet of the whole
        // app, and each shot flashes a window.
        string? only = options is [.., "--only", "analysis" or "updates" or "settings" or "welcome"] ? options[^1] : null;
        string[] rest = only is null ? options : options[..^2];
        UiLanguage? language = rest switch
        {
            [] => UiLanguage.English,
            ["--language", var tag] => UiLanguage.ForTools(tag),
            _ => null,
        };
        if (language is null)
        {
            Console.Error.WriteLine("Usage: TrayKey.exe --snapshots <folder> --theme light|dark|high-contrast "
                + "[--language en|es|qps-ploc] [--only analysis|updates|settings|welcome]");
            return 2;
        }

        bool dark = PrepareDeveloperRun(language, theme);
        SnapshotRunner.Run(folder, dark, highContrast: theme == "high-contrast", only);
        return 0;
    }

    private static int RunOpening(string folder, string theme, string[] options)
    {
        UiLanguage? language = options switch
        {
            [] => UiLanguage.English,
            ["--language", var tag] => UiLanguage.ForTools(tag),
            _ => null,
        };
        if (language is null)
        {
            Console.Error.WriteLine("Usage: TrayKey.exe --opening <folder> --theme light|dark|high-contrast [--language en|es|qps-ploc]");
            return 2;
        }

        bool dark = PrepareDeveloperRun(language, theme);
        return OpeningFilm.Run(folder, dark, highContrast: theme == "high-contrast");
    }

    private static int RunMotion(string folder, string theme, string[] options)
    {
        int seconds = 40;
        bool light = true;
        UiLanguage language = UiLanguage.English;
        for (int i = 0; i < options.Length; i++)
        {
            if (options[i] == "--no-light")
            {
                light = false;
            }
            else if (options[i] == "--language" && i + 1 < options.Length && UiLanguage.ForTools(options[++i]) is { } chosen)
            {
                language = chosen;
            }
            else if (options[i] == "--cap" && i + 1 < options.Length && options[++i] == "60")
            {
                FrameSources.CapAtSixty = true;
            }
            else if (options[i] == "--frames" && i + 1 < options.Length && ParseFrames(options[++i]) is { } waiter)
            {
                FrameSources.Choice = waiter;
            }
            else if (!(options[i] == "--seconds" && i + 1 < options.Length && int.TryParse(options[++i], out seconds) && seconds is >= 5 and <= 600))
            {
                Console.Error.WriteLine("Usage: TrayKey.exe --motion <folder> --theme light|dark|high-contrast [--seconds 5-600] " +
                    "[--no-light] [--frames compositor|dwmflush] [--cap 60] [--language en|es|qps-ploc]");
                return 2;
            }
        }

        bool dark = PrepareDeveloperRun(language, theme);
        return MotionRunner.Run(folder, dark, highContrast: theme == "high-contrast", seconds, light);
    }

    /// <summary>The waiter <c>--frames</c> names, or null for a word that is not one or a compositor clock this Windows does not have.</summary>
    private static FrameSources.WaiterChoice? ParseFrames(string name) => name switch
    {
        "compositor" when CompositorClockWaiter.IsAvailable() => FrameSources.WaiterChoice.Compositor,
        "dwmflush" => FrameSources.WaiterChoice.DwmFlush,
        _ => null,
    };

    /// <summary>What the developer tools do before they show anything: the words in the chosen language, and the standard controls in the
    /// theme's colour mode (high contrast is shown on the dark one: it is a black theme). Returns whether the theme is a dark one.</summary>
    private static bool PrepareDeveloperRun(UiLanguage language, string theme)
    {
        UiLanguage.Apply(language);
        ApplicationConfiguration.Initialize();
        bool dark = theme is "dark" or "high-contrast";
        FollowSystemColours(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        return dark;
    }

    /// <summary>Has the standard controls, the menu included, take the light or dark of Windows; the panel paints its own colours from
    /// <see cref="WindowsTheme"/>.</summary>
    private static void FollowSystemColours(SystemColorMode mode) => Application.SetColorMode(mode);

    /// <summary>Writes what went wrong, with its stack trace, to the local log. If the process is about to end (<paramref name="processEnds"/>)
    /// it starts a new copy and shows nothing, unless <see cref="CrashPolicy"/> says a restart would loop; otherwise it says where the log
    /// is in a dialog, which carries no exception text of its own. Nothing is sent anywhere.</summary>
    private static void ReportCrash(Exception? exception, RollingFileLog log, bool processEnds, bool afterCrash)
    {
        TimeSpan uptime = Stopwatch.GetElapsedTime(StartedAt);
        log.Record("crash", CrashPolicy.Describe(exception?.ToString(), uptime, AppVersion.Full));
        if (processEnds)
        {
            // What happens next is decided below, and Windows starting a copy as well would make two.
            CrashPolicy.NativeRestart?.Withdraw();
        }

        if (processEnds && CrashPolicy.Decide(afterCrash, uptime, CrashPolicy.Quitting) == CrashResponse.Restart && TryStartNewCopy(log))
        {
            return;
        }

        // The log has the detail already. A failure to find the words must not hide the failure that is being reported, so English is the way out.
        string text;
        try
        {
            string details = Words.Format(Strings.Dialog_CrashDetails, log.FilePath);
            text = $"{Strings.Dialog_CrashHeadline}{Environment.NewLine}{Environment.NewLine}{details}";
        }
        catch (System.Resources.MissingManifestResourceException)
        {
            text = $"TrayKey hit an error and cannot carry on.{Environment.NewLine}{Environment.NewLine}Details were written to {log.FilePath}";
        }

        MessageBox.Show(
            text,
            DisplayText.AppName,
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    /// <summary>Starts a copy of the app that takes over as this one ends. False if Windows will not start it.</summary>
    private static bool TryStartNewCopy(RollingFileLog log)
    {
        string? path = Environment.ProcessPath;
        if (path is null)
        {
            return false;
        }

        try
        {
            var start = new ProcessStartInfo(path, CrashPolicy.RestartArgument)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty,
            };
            using Process? copy = Process.Start(start);
            if (copy is null)
            {
                return false;
            }

            log.Record("app", "starting a new copy after the crash");
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            log.Record("app", $"could not start a new copy: {exception.Message}");
            return false;
        }
    }
}
