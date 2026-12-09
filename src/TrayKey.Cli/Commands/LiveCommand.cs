// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.Cli.Reports;

namespace TrayKey.Cli.Commands;

/// <summary>No <c>--file</c> and no <c>--eval</c>: the system audio (or, with <c>--mic</c>, the default microphone), listened to until Ctrl+C or
/// <c>--duration</c>, with each reading printed.</summary>
internal static class LiveCommand
{
    public static async Task<int> RunAsync(IKeyDetector? keyDetector, ITempoDetector tempoDetector, CommandLineOptions options)
    {
        var buffer = new ListeningBuffer(KeyCommand.AnalysisSampleRate, options.WindowSeconds);

        // Supervised, so a change of output device (or unplugging one) restarts capture on the new
        // default instead of ending the session.
        await using var capture = new CaptureSupervisor(
            buffer, processing: options.MicrophoneProcessing ?? MicrophoneProcessing.Raw, stage: options.StageOptions);
        capture.StatusChanged += (_, status) => Console.WriteLine(status switch
        {
            { IsCapturing: true, Problem: CaptureProblem.None } =>
                $"{DateTime.Now:HH:mm:ss}  -- capturing {status.DeviceName} ({status.MixFormat}){Processing(status)} --",
            { Problem: not CaptureProblem.None and var problem } => $"{DateTime.Now:HH:mm:ss}  -- capture problem: {problem} --",
            _ => $"{DateTime.Now:HH:mm:ss}  -- capture stopped --",
        });

        if (options.Microphone)
        {
            await capture.SwitchSourceAsync(AudioSource.Microphone);
        }

        await capture.StartAsync();
        if (!capture.Status.IsCapturing)
        {
            Console.Error.WriteLine(options.Microphone
                ? $"The microphone could not be started ({capture.Status.Problem}); will keep trying unless Windows refuses it."
                : "No output device to listen to yet; will keep trying.");
        }

        // A new track announced by the player starts a new analysis, even with no gap in the audio. The
        // titles are printed for the person at the console and are never written anywhere else.
        using var mediaSessions = new MediaSessionWatcher();
        using TrackFollower? follower = options.MediaSessions && !options.Microphone && await mediaSessions.StartAsync()
            ? new TrackFollower(mediaSessions, buffer)
            : null;
        if (follower is not null)
        {
            Console.WriteLine("Media sessions: on. A track the player announces starts a new analysis.");
            follower.TrackChanged += (_, track) => Console.WriteLine(track is null
                ? $"{DateTime.Now:HH:mm:ss}  -- nothing is announcing a track --"
                : $"{DateTime.Now:HH:mm:ss}  -- now playing: {Describe(track)} --");
        }
        else
        {
            Console.WriteLine(options.Microphone ? "Media sessions off: they say nothing of the room, so only the audio marks a new track."
                : options.MediaSessions ? "Media sessions unavailable: only the audio marks a new track."
                : "Media sessions off: only the audio marks a new track.");
        }

        // A player that says it plays while nothing is heard: another output, exclusive mode or protected audio.
        using InaudiblePlaybackWatch? unheardWatch = follower is null ? null : new InaudiblePlaybackWatch(mediaSessions, buffer);
        if (unheardWatch is not null)
        {
            unheardWatch.Changed += (_, track) => Console.WriteLine(track is null
                ? $"{DateTime.Now:HH:mm:ss}  -- sound again --"
                : $"{DateTime.Now:HH:mm:ss}  -- {PlayerNames.Of(track.SourceApp) ?? "the player"} says it is playing, but nothing is heard: " +
                    $"another output, exclusive mode or protected audio? --");
        }

        Console.WriteLine();
        Console.WriteLine("Play something. Ctrl+C to stop.");
        Console.WriteLine();

        using var cancellation = new CancellationTokenSource();
        if (options.DurationSeconds > 0)
        {
            cancellation.CancelAfter(TimeSpan.FromSeconds(options.DurationSeconds));
        }

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        Task levels = options.Levels ? PrintLevelsAsync(capture, cancellation.Token) : Task.CompletedTask;

        var analyzer = new LiveAnalyzer(buffer, keyDetector, tempoDetector, options.ToAnalyzerOptions());
        var printer = new ReadingPrinter();

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token);
            while (!cancellation.IsCancellationRequested)
            {
                ListeningReading reading = analyzer.Analyze(Environment.TickCount64);
                printer.Print(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), reading);

                // Same rule as the tray: a timer while music plays, the buffer (and no timer) while idle.
                await analyzer.WaitUntilDueAsync(reading, Environment.TickCount64, cancellationToken: cancellation.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C or --duration: the expected way out.
        }

        await cancellation.CancelAsync();
        await levels;
        Console.WriteLine();
        Console.WriteLine("Stopped.");
        return 0;
    }

    /// <summary>How the microphone is captured, for the status line: ", raw" or ", with Windows' processing"; nothing for the PC's sound.</summary>
    private static string Processing(CaptureStatus status) => status.Processing switch
    {
        "raw" => ", raw",
        { } other => $", with {other} processing",
        null => string.Empty,
    };

    /// <summary>One line a second of how loud the microphone was: the whole second's RMS, the 10th and 90th percentile of its 10 ms blocks and the
    /// loudest sample, in dBFS, then what the stage made of it: the share of the band above the room's own sound, its gain and whether it heard
    /// music. Nothing of the audio is kept: only these numbers are printed.</summary>
    private static async Task PrintLevelsAsync(CaptureSupervisor capture, CancellationToken cancellation)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(cancellation))
            {
                if (capture.Level?.Snapshot() is { } level)
                {
                    string stage = capture.Stage is { } heard
                        ? Invariant.Format($"  room {100 * heard.RoomShare,5:F1} %  gain {heard.GainDb,4:F1} dB  music {Answer(heard.IsMusic)}")
                        : string.Empty;
                    Console.WriteLine(
                        Invariant.Format($"{DateTime.Now:HH:mm:ss}  level  rms {level.RmsDb,6:F1}  p10 {level.P10Db,6:F1}  p90 {level.P90Db,6:F1}")
                        + Invariant.Format($"  peak {level.PeakDb,6:F1}  dBFS") + stage);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The run ended.
        }
    }

    private static string Answer(bool yes) => yes ? "yes" : "no";

    private static string Describe(NowPlaying track) =>
        track.Artist.Length > 0 ? $"{track.Artist} - {track.Title}" : track.Title;
}
