// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Runtime.InteropServices;
using TrayKey.Audio;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.App;

/// <summary>What is running on, and what it was doing, on the clipboard for a bug report.</summary>
internal static class DiagnosticsCopier
{
    /// <summary>What the report says the app was doing when it was asked for: the capture, which key detection runs and its name, whether listening
    /// is paused, whether media sessions are followed, and what the last reading said (<c>null</c> before the first). What it listens to, and,
    /// on the microphone, how loud the last second was in dBFS (<c>null</c> when it has not been measured): a level, never audio. Whether the
    /// person chose the output and the microphone, or the app follows Windows' defaults (the device in use is the capture's).</summary>
    internal sealed record Snapshot(
        CaptureStatus Capture,
        KeyDetectionMode KeyMode,
        string KeyDetectorName,
        bool Paused,
        bool FollowsMediaSessions,
        ListeningState? LastState,
        AudioSource Source = AudioSource.ThisPc,
        double? InputLevelDb = null,
        bool AutomaticLightDelay = false,
        int LightDelayMilliseconds = 0,
        bool OutputChosen = false,
        bool InputChosen = false);

    public static void Copy(RollingFileLog log, Snapshot now) =>
        Clipboard.SetText(Compose(now, log.Recent(DiagnosticsReport.EventCount)));

    /// <summary>The report, in English whoever asks: a bug report reads the same whoever files it.</summary>
    internal static string Compose(Snapshot now, IReadOnlyList<DiagnosticEvent> events)
    {
        string capture = now.Capture switch
        {
            { IsCapturing: true } => $"{now.Capture.DeviceName} ({now.Capture.MixFormat})",
            { Problem: not CaptureProblem.None } => EnglishProblem(now.Capture.Problem),
            _ => "not capturing",
        };

        (string, string)[] facts =
        [
            ("Version", AppVersion.Full),
            (".NET", RuntimeInformation.FrameworkDescription),
            ("Windows", RuntimeInformation.OSDescription),
            ("Key detection", now.KeyMode switch { KeyDetectionMode.Full => now.KeyDetectorName,
                KeyDetectionMode.Basic => $"basic ({now.KeyDetectorName})", _ => "unavailable" }),
            ("Capture", capture),
            ("Listening to", now.Source == AudioSource.Microphone ? $"microphone ({Processing(now.Capture)})" : "this PC"),
            .. now.Source == AudioSource.Microphone && now.InputLevelDb is { } level
                ? new[] { ("Input level", string.Create(CultureInfo.InvariantCulture, $"{level:0} dBFS over the last second")) }
                : [],
            ("Devices", $"output {Choice(now.OutputChosen)}, input {Choice(now.InputChosen)}"),
            ("Light delay", LightDelayText(now)),
            ("Listening", now.Paused ? "paused" : "on"),
            ("Media sessions", now.FollowsMediaSessions ? "followed" : "not available or not followed"),
            ("Last reading", now.LastState is { } state ? state.ToString() : "none yet"),
            ("Log files", @"%LOCALAPPDATA%\TrayKey\logs"),
        ];

        return ProfilePaths.Hide(DiagnosticsReport.Format(facts, events));
    }

    private static string Choice(bool chosen) => chosen ? "chosen in the app" : "Windows default";

    /// <summary>What holds the light back: none on the microphone, the automatic delay and the output it was worked out from, or the one
    /// chosen.</summary>
    private static string LightDelayText(Snapshot now) => now switch
    {
        { Source: AudioSource.Microphone } => "0 ms (microphone)",
        { AutomaticLightDelay: true } => string.Create(CultureInfo.InvariantCulture,
            $"automatic, {now.LightDelayMilliseconds} ms ({Connection(now.Capture)} output)"),
        _ => string.Create(CultureInfo.InvariantCulture, $"fixed {now.LightDelayMilliseconds} ms"),
    };

    private static string Connection(CaptureStatus capture) => capture.Output switch
    {
        OutputConnection.Bluetooth => "Bluetooth",
        OutputConnection.Wired => "wired",
        _ => "unknown",
    };

    private static string Processing(CaptureStatus capture) => capture.Processing switch
    {
        "raw" => "raw",
        "Windows" => "Windows processing",
        _ => "not known yet",
    };

    internal static string EnglishProblem(CaptureProblem problem) => problem switch
    {
        CaptureProblem.DeviceStopped => "The audio device stopped.",
        CaptureProblem.NoUsableDevice => "No usable output device.",
        CaptureProblem.CouldNotStart => "Could not start listening.",
        CaptureProblem.MicrophoneBlocked => "Windows is not letting the app use the microphone.",
        CaptureProblem.NoMicrophone => "No microphone found.",
        CaptureProblem.MicrophoneUnavailable => "The microphone could not be opened.",
        CaptureProblem.MicrophoneSilent => "The microphone is silent.",
        _ => problem.ToString(),
    };
}
