// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Commands;

/// <summary>The key and tempo run, which is live capture, a file replayed, or an evaluation, all through the same
/// <see cref="LiveAnalyzer"/>.</summary>
internal static class KeyCommand
{
    /// <summary>The rate the detectors take: the key model's.</summary>
    public const int AnalysisSampleRate = SKeyOnnxKeyDetector.ModelSampleRate;

    public static async Task<int> RunAsync(CommandLineOptions options)
    {
        using var detectors = new KeyDetectors(options);

        // Tempo needs nothing. Without a key detector the harness still runs, tempo only, except for --eval, which exists
        // to score keys.
        IKeyDetector? active = detectors.Create(worker: 0, out string reason);
        var tempoDetector = new SpectralFluxTempoDetector(AnalysisSampleRate, options.ToTempoOptions());

        if (active is null)
        {
            if (options.KeyDetector is not KeyDetectorChoice.Auto)
            {
                Console.Error.WriteLine($"Cannot use the --key-detector you asked for: {reason}");
                return 2;
            }

            if ((options.EvalPath is not null && !options.Chords) || options.SectionsEvalPath is not null)
            {
                Console.Error.WriteLine($"Cannot evaluate keys: {reason}");
                return 2;
            }

            Console.Error.WriteLine($"No key detection: {reason}");
        }

        // With --json the report is the output and nothing else.
        TextWriter header = options.Json ? Console.Error : Console.Out;
        header.WriteLine($"Key         : {active?.Name ?? "(unavailable)"}");
        header.WriteLine($"Tempo       : {tempoDetector.Name}");
        header.WriteLine($"Sample rate : {AnalysisSampleRate} Hz mono");
        if (detectors.Caches.Count > 0)
        {
            header.WriteLine($"Readings    : {options.CachePath} ({detectors.Caches.Max(c => c.Loaded):N0} windows already known)");
        }

        if (options.AnalysePath is { } analysePath)
        {
            return AnalyseCommand.Run(analysePath, active, tempoDetector, options, detectors);
        }

        if (options.SectionsEvalPath is { } sectionsPath)
        {
            return SectionsCommand.Run(sectionsPath, active!, tempoDetector, options, detectors);
        }

        if (options.EvalPath is { } evalPath)
        {
            return options.Chords
                ? ChordCommand.Run(evalPath, options, detectors)
                : EvalCommand.Run(evalPath, active!, tempoDetector, options, detectors);
        }

        return options.FilePath is { } path
            ? FileCommand.Run(path, active, tempoDetector, options, detectors)
            : await LiveCommand.RunAsync(active, tempoDetector, options);
    }
}
