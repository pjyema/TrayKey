// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.ChordDetection;
using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Updating;

namespace TrayKey.Tray.Tools;

/// <summary><c>TrayKey.exe --self-test</c>: proves a copy of the app works as unpacked, without audio hardware. The release workflow runs it on
/// the ZIP it built, on a machine that never built the app, and a person can run it when the key never appears. It loads the key models
/// from where the app looks for them, runs TrayKey's own networks and madmom's (when the copy carries them), S-KEY and the tempo detector on
/// fifteen seconds of synthesised music (an A minor progression over a 120 BPM beat), and builds the panel off screen, which loads the
/// Windows Desktop runtime the app carries. Each step prints one line; the exit code is 0 only when every step passed. Nothing is written anywhere
/// and no device is opened.</summary>
internal static class SelfTest
{
    private const int Rate = SKeyOnnxKeyDetector.ModelSampleRate;

    /// <param name="output">Where the steps are written.</param>
    /// <param name="countSockets">How many sockets this process holds, or <c>null</c> when Windows could not say; a test passes its own.</param>
    public static int Run(TextWriter output, Func<int?>? countSockets = null)
    {
        bool passed = true;
        void Report(bool ok, string what)
        {
            output.WriteLine($"{(ok ? "pass" : "FAIL")}  {what}");
            passed &= ok;
        }

        output.WriteLine($"{DisplayText.AppName} {AppVersion.Full} self-test, {AppContext.BaseDirectory}");
        ReportVisualCppRuntime(output, Report, AppContext.BaseDirectory);
        float[] music = Music();

        // TrayKey's own networks are what the app listens with when this copy carries them. Without them it runs S-KEY and madmom's, which is a note;
        // a file that is there and cannot be used is a failure, or the app would listen with the others and nobody would know.
        using (TrayKeyOnnxKeyDetector? own = ModelLocator.TryCreateTrayKeyDetector(out string ownProblem))
        {
            if (own is null && ModelLocator.HasTrayKeyModelFile())
            {
                Report(false, $"TrayKey's own key model: {ownProblem}");
            }
            else if (own is null)
            {
                output.WriteLine($"note  TrayKey's own key model: not in this copy ({ownProblem})");
            }
            else
            {
                bool analysed = own.TryAnalyze(music, out KeyScores? scores);
                Report(analysed,
                    analysed ? $"TrayKey's own key model: heard {KeyNames.Musical(scores!.Best)}" : "TrayKey's own key model: no answer");
            }
        }

        using (SKeyOnnxKeyDetector? skey = ModelLocator.TryCreateSKeyDetector(out string problem))
        {
            if (skey is null)
            {
                Report(false, $"key model: {problem}");
            }
            else
            {
                bool analysed = skey.TryAnalyze(music, out KeyScores? scores);
                Report(analysed, analysed ? $"key model: S-KEY heard {KeyNames.Musical(scores!.Best)}" : "key model: S-KEY gave no answer");
            }
        }

        // madmom's network is optional (a copy without it runs S-KEY alone), so its absence is a note; a copy that carries
        // it must be able to run it.
        using (MadmomOnnxKeyDetector? madmom = ModelLocator.TryCreateMadmomDetector(out string madmomProblem))
        {
            if (madmom is null)
            {
                output.WriteLine($"note  second key model: not in this copy, S-KEY alone ({madmomProblem})");
            }
            else
            {
                bool analysed = madmom.TryAnalyze(music, out KeyScores? scores);
                Report(analysed,
                    analysed ? $"second key model: madmom heard {KeyNames.Musical(scores!.Best)}" : "second key model: madmom gave no answer");
            }
        }

        using (var chroma = new ChromaTemplateKeyDetector(Rate))
        {
            bool analysed = chroma.TryAnalyze(music, out KeyScores? scores);
            Report(analysed, analysed ? $"basic key detection: heard {KeyNames.Musical(scores!.Best)}" : "basic key detection: no answer");
        }

        var tempo = new SpectralFluxTempoDetector(Rate);
        bool hasTempo = tempo.TryAnalyze(music, out TempoScores? tempoScores);
        double bpm = hasTempo ? tempoScores!.BestBpm : 0;
        Report(hasTempo && TempoComparison.IsAccurateUpToOctave(120, bpm),
            hasTempo ? $"tempo: {bpm:F0} BPM (played at 120)" : "tempo: no pulse found");

        ReportBeatModel(output, Report, music);
        ReportChordModel(output, Report, music);
        ReportLanguages(Report);

        try
        {
            using var panel = new InfoPanel();
            panel.ShowState(new PanelState { Capture = new CaptureStatus(true, "self-test", CaptureProblem.None) });
            panel.LayOutPending();
            Report(true, "panel: built");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Report(false, $"panel: {exception.GetType().Name}: {exception.Message}");
        }

        // Before the sockets are counted: loading the optional update component must hold none either (it makes no check here).
        ReportUpdateComponent(output, Report, AppContext.BaseDirectory);
        ReportSockets(Report, countSockets ?? (() => OpenSockets.CountOf(Environment.ProcessId)));

        output.WriteLine(passed ? "All steps passed." : "A step failed.");
        return passed ? 0 : 1;
    }

    /// <summary>The update checker is optional (the portable ZIP, and an install that left its box unticked, do not have it), so its absence is a
    /// note; a copy that carries it must be able to load it. Loading is all that happens: no look for an update is made, so nothing is
    /// sent.</summary>
    internal static void ReportUpdateComponent(TextWriter output, Action<bool, string> report, string folder)
    {
        if (!File.Exists(Path.Combine(folder, UpdateComponent.FileName)))
        {
            output.WriteLine("note  update component: not in this copy, no update check");
            return;
        }

        var problems = new List<string>();
        bool loaded = UpdateComponent.TryLoad(folder, problems.Add) is not null;
        report(loaded, loaded ? "update component: loaded (no check made)" : $"update component: {string.Join("; ", problems)}");
    }

    /// <summary>The Visual C++ runtime files ONNX Runtime's native library is built against.</summary>
    internal static readonly string[] VisualCppRuntimeFiles = ["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll"];

    /// <summary>A released copy carries the Visual C++ runtime beside the app, since a clean Windows has none and ONNX Runtime will not load
    /// without it. The machine that runs this test usually has the runtime installed, so the key model passing here proves nothing about it:
    /// the files themselves are looked for. Only a self-contained copy (one that carries .NET's own host) is a released one; a build in the
    /// source tree uses the machine's .NET and the machine's runtime, so there it is a note.</summary>
    internal static void ReportVisualCppRuntime(TextWriter output, Action<bool, string> report, string folder)
    {
        if (!File.Exists(Path.Combine(folder, "hostfxr.dll")))
        {
            output.WriteLine("note  Visual C++ runtime: not looked for in a build that uses the machine's .NET");
            return;
        }

        string[] missing = [.. VisualCppRuntimeFiles.Where(file => !File.Exists(Path.Combine(folder, file)))];
        report(missing.Length == 0,
            missing.Length == 0 ? "Visual C++ runtime: beside the app" : $"Visual C++ runtime: {string.Join(", ", missing)} missing beside the app");
    }

    /// <summary>The app makes no network call, and ONNX Runtime's own telemetry is switched off: after the models loaded and ran, the process
    /// holds no TCP or UDP endpoint at all.</summary>
    internal static void ReportSockets(Action<bool, string> report, Func<int?> countSockets)
    {
        int? sockets = countSockets();
        report(sockets == 0, sockets switch
        {
            0 => "network: no sockets",
            null => "network: Windows could not list this process's sockets",
            _ => $"network: this process holds {sockets} socket(s)",
        });
    }

    /// <summary>Every language the app has is beside it: a copy that lost its <c>es\</c> folder would speak English to everyone and say
    /// nothing, so each language's word for "Quit" must be found and must not be the English one.</summary>
    private static void ReportLanguages(Action<bool, string> report)
    {
        CultureInfo before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(UiLanguage.English.Tag);
            string english = Strings.Menu_Quit;
            foreach (UiLanguage language in UiLanguage.Supported.Where(language => language != UiLanguage.English))
            {
                CultureInfo.CurrentUICulture = new CultureInfo(language.Tag);
                report(Strings.Menu_Quit != english, $"words: {language.Tag} found beside the app");
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    /// <summary>The beat model is optional too (a copy without it has a light that follows the energy and the peaks), so its absence is a note; a
    /// copy that carries it must find the beat. The same fifteen seconds, a click on every beat at 120 BPM, go through the live pulse
    /// (<see cref="BeatReplay"/>) on a simulated clock, and once the follower has had <see cref="BeatSettleSeconds"/> to lock on, the
    /// beats the light was told of must be a half second apart and fall on the clicks.</summary>
    private static void ReportBeatModel(TextWriter output, Action<bool, string> report, float[] music)
    {
        if (!ModelLocator.TryReadBeatModel(out string json, out string problem))
        {
            output.WriteLine($"note  beat model: not in this copy, the light follows the energy and the peaks ({problem})");
            return;
        }

        if (!BeatModel.TryParse(json, out BeatModel? model, out string unreadable))
        {
            report(false, $"beat model: {unreadable}");
            return;
        }

        try
        {
            BeatReplayResult result = BeatReplay.Run(music, Rate, new MadmomBeatFollower(model), tempoDetector: null);
            double[] beats = [.. result.Times.Where(time => time >= BeatSettleSeconds)];
            double[] gaps = [.. beats.Zip(beats.Skip(1), (a, b) => b - a).Order()];
            double gap = gaps.Length == 0 ? 0 : Statistics.UpperMedian(gaps);
            double[] errors = [.. beats.Select(time => Math.Abs(time - (Math.Round(time / 0.5) * 0.5))).Order()];
            double error = errors.Length == 0 ? double.PositiveInfinity : Statistics.UpperMedian(errors);
            bool found = beats.Length >= MinimumBeatsAfterSettling && Math.Abs(gap - 0.5) <= BeatGapTolerance && error <= BeatErrorTolerance;
            report(found,
                $"beat model: told of {beats.Length} beats after {BeatSettleSeconds:0} s, a beat every {gap:0.00} s, {error * 1000:0} ms from " +
                $"the clicks (played 120 BPM)");
        }
        catch (ArgumentException exception)
        {
            report(false, $"beat model: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private const double BeatSettleSeconds = 6;

    private const int MinimumBeatsAfterSettling = 12;

    private const double BeatGapTolerance = 0.02;

    private const double BeatErrorTolerance = 0.03;

    /// <summary>The chord model is optional as madmom's key network is (a copy without it shows no chords for a song), so its absence is a note;
    /// a copy that carries it must find the chords. The same fifteen seconds are read the way a whole file is (<see cref="ChordOffline"/>), and
    /// the chords that lasted at least half a second must hold Am, Dm, E and Am in that order, as the music plays them.</summary>
    private static void ReportChordModel(TextWriter output, Action<bool, string> report, float[] music)
    {
        if (!ModelLocator.TryReadChordModel(out ChordModelData? model, out string problem))
        {
            output.WriteLine($"note  chord model: not in this copy, no chords for a song ({problem})");
            return;
        }

        try
        {
            using var detector = new MadmomOnnxChordDetector(model);
            int[] path = ChordOffline.Decode(model.Crf, ChordOffline.Scores(detector, music));
            string[] heard =
                [.. ChordSegments.Runs(path).Where(run => run.Length >= MinimumChordFrames).Select(run => ChordClasses.Labels[run.Class])];
            string[] expected = ["A:min", "D:min", "E:maj", "A:min"];
            bool found = IsInOrder(expected, heard);
            report(found, found
                ? $"chord model: heard {string.Join(", ", heard.Take(expected.Length + 1))} (played Am, Dm, E, Am)"
                : $"chord model: heard {string.Join(", ", heard)}, not Am, Dm, E, Am in order");
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or InvalidOperationException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException)
        {
            report(false, $"chord model: {exception.GetType().Name}: {exception.Message}");
        }
    }

    /// <summary>A chord that lasted fewer frames than this (a frame is a tenth of a second) is a flicker, not a chord the test counts.</summary>
    private const int MinimumChordFrames = 5;

    /// <summary>Whether <paramref name="wanted"/> are all in <paramref name="heard"/>, in that order, with other chords allowed between.</summary>
    private static bool IsInOrder(string[] wanted, string[] heard)
    {
        int next = 0;
        foreach (string label in heard)
        {
            if (next < wanted.Length && label == wanted[next])
            {
                next++;
            }
        }

        return next == wanted.Length;
    }

    private static float[] Music()
    {
        int[][] chords = [[57, 60, 64], [62, 65, 69], [64, 68, 71], [57, 60, 64]];
        var samples = new float[Rate * 15];
        var random = new Random(1);
        for (int i = 0; i < samples.Length; i++)
        {
            double t = (double)i / Rate;
            int[] chord = chords[(int)t % chords.Length];
            double withinChord = t % 1.0;
            double envelope = Math.Min(1.0, withinChord / 0.02) * Math.Exp(-1.5 * withinChord);
            double value = 0;
            foreach (int note in chord)
            {
                double frequency = 440.0 * Math.Pow(2.0, (note - 69) / 12.0);
                value += Math.Sin(2 * Math.PI * frequency * t) + (0.4 * Math.Sin(2 * Math.PI * frequency * 2 * t));
            }

            double beat = t % 0.5;
            double click = beat < 0.03 ? ((random.NextDouble() * 2) - 1) * Math.Exp(-beat / 0.006) : 0;
            samples[i] = (float)((0.08 * envelope * value) + (0.5 * click));
        }

        return samples;
    }
}
