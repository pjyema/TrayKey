// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Core.Song;

namespace TrayKey.Tray.Analysis;

/// <summary>Analyses decoded samples: <see cref="SongAnalyzer.Analyze"/> in the app, a fake in a test.</summary>
internal delegate SongReport SongAnalysis(
    float[] samples, int sampleRate, Func<SongAnalyzerParts> parts, IProgress<SongProgress>? progress, CancellationToken cancellation);

/// <summary>The two things an analysis does with a file that are not the window's: decode it, and analyse what was decoded. A test gives fakes, so
/// no audio file, model or device is needed.</summary>
internal sealed record AnalysisEngine(Func<string, CancellationToken, float[]> Read, SongAnalysis Analyze)
{
    /// <summary>The rate every detector takes: the key model's, 22,050 Hz.</summary>
    public const int SampleRate = 22050;

    /// <summary>The key and BPM alone, for the folder window: <see cref="SongAnalyzer.AnalyzeKeyAndTempo"/> in the app.</summary>
    public Func<float[], int, Func<SongAnalyzerParts>, CancellationToken, SongKeyAndTempo> KeyAndTempo { get; init; } =
        SongAnalyzer.AnalyzeKeyAndTempo;

    public static AnalysisEngine Real { get; } = new(
        (path, cancellation) => AudioFileMonoSource.ReadAll(path, SampleRate, SongAnalyzer.LongestSeconds, cancellation), SongAnalyzer.Analyze);
}
