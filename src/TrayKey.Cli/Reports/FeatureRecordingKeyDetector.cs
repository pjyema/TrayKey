// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using System.Text.Json.Serialization;
using TrayKey.KeyDetection;

namespace TrayKey.Cli.Reports;

/// <summary><c>--export-features</c>: wraps one track's key detector, sees exactly the windows it is given, and keeps its scores with the
/// window's chroma, bass chroma and tuning. After the replay the records are paired with the readings, which say when each analysis was.</summary>
/// <remarks>One per track and worker: it is not thread-safe, and neither is the profiler it owns. It never disposes the detector it wraps,
/// or the companions it runs on the same windows, which belong to the worker.</remarks>
internal sealed class FeatureRecordingKeyDetector(IKeyDetector inner, IReadOnlyList<IKeyDetector>? companions = null) : IKeyDetector
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    private readonly ChromaProfiler profiler = new(inner.RequiredSampleRate);
    private readonly IReadOnlyList<IKeyDetector> companions = companions ?? [];
    private readonly List<(double WindowSeconds, Dictionary<string, KeyScores> Scores, ChromaFeatures? Features)> records = [];

    public string Name => inner.Name;

    public string Identity => inner.Identity;

    public int RequiredSampleRate => inner.RequiredSampleRate;

    public int MinimumSampleCount => inner.MinimumSampleCount;

    /// <summary>The name a model's scores go under in the file: "traykey", "skey", "madmom", "chroma", or "fused" for a fusion.</summary>
    public static string ScoreName(IKeyDetector detector) => detector.Name switch
    {
        var name when name.Contains(" + ", StringComparison.Ordinal) => "fused",
        var name when name.StartsWith("TrayKey", StringComparison.Ordinal) => "traykey",
        var name when name.StartsWith("S-KEY", StringComparison.Ordinal) => "skey",
        var name when name.StartsWith("madmom", StringComparison.Ordinal) => "madmom",
        var name when name.StartsWith("Chroma", StringComparison.Ordinal) => "chroma",
        var name => name.ToLowerInvariant().Replace(' ', '-'),
    };

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        bool analysed = inner.TryAnalyze(monoSamples, out scores);
        if (analysed && scores is not null)
        {
            // The companions read exactly this window; one that cannot is simply missing from the line.
            var all = new Dictionary<string, KeyScores> { [ScoreName(inner)] = scores };
            foreach (IKeyDetector companion in companions)
            {
                if (companion.TryAnalyze(monoSamples, out KeyScores? other) && other is not null)
                {
                    all[ScoreName(companion)] = other;
                }
            }

            profiler.TryMeasure(monoSamples, out ChromaFeatures? features);
            records.Add(((double)monoSamples.Length / RequiredSampleRate, all, features));
        }

        return analysed;
    }

    /// <summary>The track's lines: one per analysis that gave scores, each at the time of the reading it produced. Every such reading
    /// carries the detector's scores as its raw key, so the two lists pair up in order.</summary>
    public IReadOnlyList<string> Lines(string track, MusicalKey? truth, IReadOnlyList<TimedReading> readings)
    {
        List<TimedReading> analysed = [.. readings.Where(r => r.Reading.KeyRaw is not null)];
        if (analysed.Count != records.Count)
        {
            throw new InvalidOperationException(
                $"{track}: {records.Count} analyses recorded but {analysed.Count} readings with scores; the pairing would be wrong.");
        }

        var lines = new List<string>(records.Count);
        for (int i = 0; i < records.Count; i++)
        {
            (double window, Dictionary<string, KeyScores> scores, ChromaFeatures? features) = records[i];
            lines.Add(Line(track, truth, analysed[i].AtSeconds, window, scores, features));
        }

        return lines;
    }

    /// <summary>One analysis of a whole track (<c>--one-shot</c>): the window is the track.</summary>
    public IReadOnlyList<string> WholeTrackLines(string track, MusicalKey? truth) =>
        [.. records.Select(r => Line(track, truth, r.WindowSeconds, r.WindowSeconds, r.Scores, r.Features))];

    public void Dispose()
    {
        // The wrapped detector belongs to the worker; the profiler holds nothing to release.
    }

    private static string Line(
        string track, MusicalKey? truth, double at, double window, Dictionary<string, KeyScores> scores, ChromaFeatures? features) =>
        JsonSerializer.Serialize(
            new FeatureLine
            {
                Track = track,
                Truth = truth?.Name,
                At = Math.Round(at, 3),
                Window = Math.Round(window, 3),
                Scores = scores.ToDictionary(s => s.Key, s => s.Value.AsSpan().ToArray()),
                Chroma = features?.Chroma,
                Bass = features?.Bass,
                Tuning = features is null ? null : Math.Round(features.TuningCents, 2),
            },
            Json);

    /// <summary>The file's line. Scores and chroma are in canonical order: C major first, then up to B minor; C first.</summary>
    private sealed record FeatureLine
    {
        [JsonPropertyName("track")]
        public required string Track { get; init; }

        [JsonPropertyName("truth")]
        public string? Truth { get; init; }

        [JsonPropertyName("at")]
        public double At { get; init; }

        [JsonPropertyName("window")]
        public double Window { get; init; }

        [JsonPropertyName("scores")]
        public required Dictionary<string, float[]> Scores { get; init; }

        [JsonPropertyName("chroma")]
        public double[]? Chroma { get; init; }

        [JsonPropertyName("bass")]
        public double[]? Bass { get; init; }

        [JsonPropertyName("tuning")]
        public double? Tuning { get; init; }
    }
}
