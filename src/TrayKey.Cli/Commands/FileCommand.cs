// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.Cli.Reports;
using TrayKey.Evaluation;

namespace TrayKey.Cli.Commands;

/// <summary><c>--file</c>: a file replayed through the live path on a simulated clock, faster than real time.</summary>
internal static class FileCommand
{
    public static int Run(string path, IKeyDetector? keyDetector, ITempoDetector tempoDetector, CommandLineOptions options, KeyDetectors detectors)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"File not found: {path}");
            return 2;
        }

        Console.WriteLine($"Source      : {path}");

        float[] samples;
        try
        {
            samples = AudioFileMonoSource.ReadAll(path, KeyCommand.AnalysisSampleRate);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Cannot read {path}: {exception.Message}");
            return 2;
        }

        double duration = (double)samples.Length / KeyCommand.AnalysisSampleRate;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Length      : {duration:F1} s"));
        Console.WriteLine();

        // Replayed through the live path on a simulated clock: this is what the tray would have shown
        // while the file played, warm-up and all.
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            samples, KeyCommand.AnalysisSampleRate, keyDetector, tempoDetector, options.WindowSeconds, options.ToAnalyzerOptions(),
            continuity: options.ReplayContinuity, asMicrophone: options.ReplayStage);

        if (options.DumpPath is { } dumpPath)
        {
            Dump.WriteReplay(dumpPath, Path.GetFileNameWithoutExtension(path), samples, KeyCommand.AnalysisSampleRate, readings, tempoDetector);
        }

        var printer = new ReadingPrinter();
        foreach (TimedReading timed in readings)
        {
            printer.Print(string.Create(CultureInfo.InvariantCulture, $"[{timed.AtSeconds,6:F1}s]"), timed.Reading);
        }

        Console.WriteLine();
        foreach (string line in ReadingFormatter.Summarise(ReplayStatistics.From(readings, duration)))
        {
            Console.WriteLine(line);
        }

        detectors.ReportCaches();
        return 0;
    }
}
