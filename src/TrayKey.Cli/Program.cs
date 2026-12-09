// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli;
using TrayKey.Cli.Commands;

// Console harness: one entry point for the modes below, which all run the same listening pipeline (LiveAnalyzer) the tray runs,
// with the raw detector output printed beside the smoothed result so both can be judged.

CommandLineOptions? options = CommandLineOptions.Parse(args);
if (options is null)
{
    CommandLineUsage.Print();
    return 1;
}

// The whole-song modes (--analyse, --sections-eval) make their detectors with the key and tempo run's, so they are started from there.

// Pooling finished runs reads JSON only.
if (options.PoolPairs.Count > 0)
{
    return PoolCommand.Run(options);
}

// Scoring another tool's predictions (keys; with --beats, the beats in its files) runs no detector at all, so it works without the model too.
if (options.ScorePath is not null)
{
    return options.Beats ? BeatCommand.Score(options) : EvalCommand.Score(options);
}

// The beat light's pulse: its own model and loop, live or replayed over a manifest, with the tempo the panel shows to take its range from.
if (options.Beats)
{
    return await BeatCommand.RunAsync(options);
}

return await KeyCommand.RunAsync(options);
