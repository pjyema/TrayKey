// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli.Scoring;

namespace TrayKey.Cli.Commands;

/// <summary><c>--pool</c>: finished runs compared with their baselines, with one interval over all of them. Reads JSON only.</summary>
internal static class PoolCommand
{
    public static int Run(CommandLineOptions options) =>
        options.Beats ? BeatComparison.Pool(options.PoolPairs) : EvaluationComparison.Pool(options.PoolPairs);
}
