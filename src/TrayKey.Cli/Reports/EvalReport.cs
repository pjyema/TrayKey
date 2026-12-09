// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli.Reports;

/// <summary>The machine-readable form of an <c>--eval</c> run: a baseline, or the input to <c>--compare</c>.</summary>
internal sealed record EvalReport
{
    public required DateTimeOffset GeneratedAt { get; init; }

    /// <summary>The machine the run was made on: the CPU, the OS, the .NET and ONNX Runtime versions. Two machines of the same kind give
    /// identical answers, but another CPU or ONNX Runtime may not, so <c>--compare</c> notes when two reports' machines differ. Null in
    /// older reports.</summary>
    public string? Machine { get; init; }

    /// <summary>The key detector that ran: "S-KEY (ONNX) + madmom (ONNX)" for the fusion the tray runs, "S-KEY (ONNX)" alone.
    /// <c>--compare</c> notes when two reports' detectors differ. Null in older reports.</summary>
    public string? KeyDetector { get; init; }

    /// <summary>The flags that changed what the run measured (<see cref="CommandLineOptions.EvalSettings"/>), or "defaults";
    /// <c>--compare</c> warns when a run and its baseline differ in them. Null in older reports.</summary>
    public string? Settings { get; init; }
    public required IReadOnlyList<TrackReport> Tracks { get; init; }
    public required EvalSummary Summary { get; init; }
}
