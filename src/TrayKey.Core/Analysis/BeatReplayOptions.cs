// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>How a replay of the beat light is run.</summary>
public sealed record BeatReplayOptions
{
    /// <summary>Audio time between two frames of the panel: 1/60 s, the frame clock's.</summary>
    public double FrameSeconds { get; init; } = 1.0 / 60;

    public double BufferSeconds { get; init; } = 15;

    public double MaxSecondsPerAdvance { get; init; } = 0.5;

    public LiveAnalyzerOptions? Analyzer { get; init; }
}
