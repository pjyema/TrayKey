// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli.Scoring;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Commands;

/// <summary><c>--eval</c> with a detector: every labelled track of a folder or manifest replayed and scored, or run in one shot, on as
/// many workers as <c>--jobs</c> says.</summary>
internal static class EvalCommand
{
    public static int Score(CommandLineOptions options) => KeyEvaluation.Score(options.EvalPath!, options.ScorePath!, options);

    public static int Run(string evalPath, IKeyDetector active, SpectralFluxTempoDetector tempoDetector, CommandLineOptions options,
        KeyDetectors detectors)
    {
        // C4's oracle: always the chroma detector, run alongside whatever model is the primary - not beside chroma itself,
        // which would trivially agree with itself. --key-only skips it, and the tempo detector, since a sweep of key
        // smoothing has no use for either. --one-shot needs neither.
        bool withOracle = options.KeyDetector is not KeyDetectorChoice.Chroma && !options.KeyOnly && !options.OneShot;
        IKeyDetector? Oracle()
        {
            if (!withOracle)
            {
                return null;
            }

            var oracle = new ChromaTemplateKeyDetector(KeyCommand.AnalysisSampleRate);
            detectors.Own(oracle);
            return oracle;
        }

        // --with: the companions every worker runs beside its key detector for --export-features (their files were
        // checked by the options, but a model may still be missing).
        IReadOnlyList<IKeyDetector>? Companions(int worker)
        {
            List<IKeyDetector> made = [];
            foreach (string name in options.Companions)
            {
                IKeyDetector? model = name == "madmom"
                    ? ModelLocator.TryCreateMadmomDetector(out string why)
                    : ModelLocator.TryCreateSKeyDetector(out why);
                if (model is null)
                {
                    throw new InvalidOperationException($"--with {name}: {why}");
                }

                made.Add(detectors.Cached(model, worker));
            }

            return made;
        }

        // --jobs: every further worker gets detectors of its own, of the same kind as the first, which exists: the eval
        // stopped before this if it could not be made.
        List<EvalWorker> workers =
            [new EvalWorker(active, options.KeyOnly || options.OneShot ? null : tempoDetector, Oracle(), Companions(0))];
        for (int worker = 1; worker < options.Jobs; worker++)
        {
            ITempoDetector? workerTempo = options.KeyOnly || options.OneShot
                ? null
                : new SpectralFluxTempoDetector(KeyCommand.AnalysisSampleRate, options.ToTempoOptions());
            workers.Add(new EvalWorker(detectors.Create(worker, out _)!, workerTempo, Oracle(), Companions(worker)));
        }

        int exitCode = options.OneShot
            ? KeyEvaluation.OneShot(evalPath, workers, options)
            : KeyEvaluation.Run(evalPath, workers, options);
        detectors.ReportCaches();
        return exitCode;
    }
}
