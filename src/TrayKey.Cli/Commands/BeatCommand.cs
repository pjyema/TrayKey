// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Globalization;
using System.Text;
using TrayKey.Audio;
using TrayKey.Cli.Scoring;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Commands;

/// <summary>The <c>--beats</c> modes: another tool's beat files scored, the pulse replayed over a manifest and scored, or the pulse
/// followed now.</summary>
internal static class BeatCommand
{
    private const int SampleRate = 22050;

    public static int Score(CommandLineOptions options) => BeatEvaluation.Score(options.EvalPath!, options.ScorePath!, options);

    /// <summary>Replays the pulse over the manifest, or, without one, follows the music now.</summary>
    public static async Task<int> RunAsync(CommandLineOptions options) =>
        options.EvalPath is { } manifest ? BeatEvaluation.Replay(manifest, options) : await FollowAsync(options);

    /// <summary><c>--beats</c> without <c>--eval</c>: the beat light's pulse, live from the system audio or from a file replayed through
    /// the same live path, with each beat the light is told of printed with its time, the tempo shown and how sure the pulse is.
    /// <c>--beats-out</c> writes a file's beats as a <c>.beats</c> file, <c>--pulse-dump</c> the pulse's state at each frame of the panel.</summary>
    private static async Task<int> FollowAsync(CommandLineOptions options)
    {
        if (!ModelLocator.TryReadBeatModel(out string json, out string reason))
        {
            Console.Error.WriteLine($"No beat model: {reason}");
            return 2;
        }

        if (!BeatModel.TryParse(json, out BeatModel? model, out string unreadable))
        {
            Console.Error.WriteLine($"Cannot read the beat model: {unreadable}");
            return 2;
        }

        var follower = new MadmomBeatFollower(model);
        var tempo = new SpectralFluxTempoDetector(SampleRate, options.ToTempoOptions());
        Console.WriteLine($"Beats       : madmom 2016 online beat networks and DBN, {BeatEvaluation.Settings()}");
        Console.WriteLine($"Sample rate : {SampleRate} Hz mono");

        return options.FilePath is { } path
            ? RunFile(path, follower, tempo, options)
            : await RunLiveAsync(follower, tempo, options);
    }

    private static int RunFile(string path, MadmomBeatFollower follower, SpectralFluxTempoDetector tempo, CommandLineOptions options)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"File not found: {path}");
            return 2;
        }

        float[] samples;
        try
        {
            samples = AudioFileMonoSource.ReadAll(path, SampleRate);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Cannot read {path}: {exception.Message}");
            return 2;
        }

        Console.WriteLine($"Source      : {path}");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Length      : {(double)samples.Length / SampleRate:F1} s"));
        Console.WriteLine();

        const string dumpHeader = "seconds,tempo_shown,found,period,stability,energy,peak,peak_height,beat0,beat1,beat2,beat3\n";
        StringBuilder? dump = options.PulseDumpPath is null ? null : new StringBuilder(dumpHeader);
        Action<double, PulseState, double?>? onFrame = dump is null ? null : (at, state, shown) => AppendFrame(dump, at, state, shown);
        BeatReplayResult result = BeatReplay.Run(samples, SampleRate, follower, tempo, BeatEvaluation.ReplayOptions(options), onFrame);

        foreach (ToldBeat beat in result.Beats)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{beat.AtSeconds,7:F2} s  beat at {beat.Seconds,7:F3} s  " +
                    $"{(beat.TempoShown is { } shown ? shown.ToString("F0", CultureInfo.InvariantCulture) : "-"),4} BPM shown  stability " +
                    $"{beat.Stability:F2}"));
        }

        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{result.Beats.Count} beats told of; the tempo shown, over the track: " +
            $"{(result.ShownTempo is { } typical ? typical.ToString("F0", CultureInfo.InvariantCulture) + " BPM" : "none")}"));
        if (options.BeatsOutPath is { } beatsPath)
        {
            File.WriteAllText(beatsPath, BeatEvaluation.BeatsText(result.Times));
            Console.WriteLine($"Wrote {beatsPath}");
        }

        if (dump is not null)
        {
            File.WriteAllText(options.PulseDumpPath!, dump.ToString());
            Console.WriteLine($"Wrote {options.PulseDumpPath}");
        }

        return 0;
    }

    private static void AppendFrame(StringBuilder csv, double at, PulseState state, double? shown)
    {
        static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        csv.Append(Number(at)).Append(',').Append(shown is { } s ? Number(s) : string.Empty)
            .Append(',').Append(state.Found.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(Number(state.PeriodSeconds))
            .Append(',').Append(Number(state.Stability))
            .Append(',').Append(Number(state.Energy))
            .Append(',').Append(state.PeakTicks is { } peak ? Number(BeatReplay.Seconds(peak)) : string.Empty)
            .Append(',').Append(Number(state.PeakHeight));
        for (int i = 0; i < 4; i++)
        {
            csv.Append(',').Append(i < state.BeatTicks.Count ? Number(BeatReplay.Seconds(state.BeatTicks[i])) : string.Empty);
        }

        csv.Append('\n');
    }

    private static async Task<int> RunLiveAsync(MadmomBeatFollower follower, SpectralFluxTempoDetector tempo, CommandLineOptions options)
    {
        var buffer = new ListeningBuffer(SampleRate, options.WindowSeconds);
        await using var capture = new CaptureSupervisor(buffer);
        capture.StatusChanged += (_, status) => Console.WriteLine(status switch
        {
            { IsCapturing: true } => $"{DateTime.Now:HH:mm:ss}  -- capturing {status.DeviceName} ({status.MixFormat}) --",
            { Problem: { } problem } => $"{DateTime.Now:HH:mm:ss}  -- capture problem: {problem} --",
            _ => $"{DateTime.Now:HH:mm:ss}  -- capture stopped --",
        });

        await capture.StartAsync();
        if (!capture.Status.IsCapturing)
        {
            Console.Error.WriteLine("No output device to listen to yet; will keep trying.");
        }

        Console.WriteLine();
        Console.WriteLine("Play something. Ctrl+C to stop. Each beat is printed as the light is told of it, with how far ahead of the sound it is.");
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

        var analyzer = new LiveAnalyzer(buffer, null, tempo);
        var pulse = new LivePulse(buffer, follower, new LivePulseOptions { MaxSecondsPerAdvance = new BeatReplayOptions().MaxSecondsPerAdvance });
        long nextAnalysis = 0;
        double? shown = null;
        long segment = -1;
        long latest = long.MinValue;
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                long now = Environment.TickCount64;
                if (now >= nextAnalysis)
                {
                    ListeningReading reading = analyzer.Analyze(now);
                    nextAnalysis = now + (long)reading.NextAnalysisDelay.TotalMilliseconds;
                    shown = reading.Tempo?.Bpm;
                }

                PulseState state = pulse.Advance();
                if (state.Segment != segment)
                {
                    segment = state.Segment;
                    latest = long.MinValue;
                }

                if (state.Found > 0 && state.BeatTicks.Count >= state.Found && state.BeatTicks[state.Found - 1] is var found
                    && (latest == long.MinValue || found - latest > TimeSpan.TicksPerSecond / 10))
                {
                    latest = found;
                    double ahead = (found - Timestamps.ToTicks(Stopwatch.GetTimestamp())) / (double)TimeSpan.TicksPerMillisecond;
                    Console.WriteLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{DateTime.Now:HH:mm:ss.fff}  beat  {(shown is { } bpm ? bpm.ToString("F0", CultureInfo.InvariantCulture) : "-"),4} " +
                            $"BPM shown  stability {state.Stability:F2}  energy {state.Energy:F2}  {ahead,+5:F0} ms ahead of now"));
                }

                await Task.Delay(16, cancellation.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C or --duration: the expected way out.
        }

        Console.WriteLine();
        Console.WriteLine("Stopped.");
        return 0;
    }
}
