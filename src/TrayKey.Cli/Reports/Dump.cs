// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NAudio.Wave;
using TrayKey.TempoDetection;

namespace TrayKey.Cli.Reports;

/// <summary>Writes every DSP stage of a replay to disk, behind <c>--dump</c>, so an audio bug can be looked at and not just guessed at.
/// Nothing here runs unless asked.</summary>
internal static class Dump
{
    private static readonly JsonSerializerOptions TrackerStateOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Writes one subfolder under <paramref name="rootDirectory"/>, named after <paramref name="trackName"/>: per listening
    /// reading, the analysed window as WAV, S-KEY's 24 raw scores (one growing CSV), the onset envelope and autocorrelation (a CSV pair
    /// per reading, only for a <see cref="SpectralFluxTempoDetector"/>), and the smoothed tracker state (one growing JSONL).</summary>
    public static void WriteReplay(
        string rootDirectory,
        string trackName,
        float[] samples,
        int sampleRate,
        IReadOnlyList<TimedReading> readings,
        ITempoDetector? tempoDetector)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(readings);

        string directory = Path.Combine(rootDirectory, SanitiseFileName(trackName));
        Directory.CreateDirectory(directory);

        var spectralFlux = tempoDetector as SpectralFluxTempoDetector;
        var keyScoresCsv = new StringBuilder("Index,AtSeconds,");
        keyScoresCsv.AppendJoin(',', MusicalKey.All().Select(k => k.Name)).Append('\n');
        var trackerJsonl = new StringBuilder();

        int index = 0;
        foreach (TimedReading timed in readings)
        {
            if (timed.Reading.State != ListeningState.Listening)
            {
                continue;
            }

            // The reading's window length already reflects how much audio the buffer held at analysis time (a partial window during
            // warm-up, zero after a segment boundary), so slicing the source by it reproduces the window exactly.
            int windowSamples = (int)Math.Round(timed.Reading.WindowSeconds * sampleRate);
            int endSample = Math.Clamp((int)Math.Round(timed.AtSeconds * sampleRate), 0, samples.Length);
            int startSample = Math.Max(0, endSample - windowSamples);
            var window = samples.AsSpan(startSample, endSample - startSample);

            WriteWav(directory, index, timed.AtSeconds, window, sampleRate);
            AppendKeyScoresRow(keyScoresCsv, index, timed);

            if (spectralFlux is not null && window.Length >= spectralFlux.MinimumSampleCount)
            {
                double[] envelope = spectralFlux.OnsetEnvelope(window);
                WriteCsvRow(directory, index, "envelope", envelope);
                WriteCsvRow(directory, index, "autocorrelation", SpectralFluxTempoDetector.Autocorrelate(envelope, envelope.Length / 2));
            }

            trackerJsonl.AppendLine(JsonSerializer.Serialize(TrackerStateLine.From(index, timed), TrackerStateOptions));
            index++;
        }

        File.WriteAllText(Path.Combine(directory, "key-scores.csv"), keyScoresCsv.ToString());
        File.WriteAllText(Path.Combine(directory, "tracker-state.jsonl"), trackerJsonl.ToString());
    }

    private static void AppendKeyScoresRow(StringBuilder csv, int index, TimedReading timed)
    {
        if (timed.Reading.KeyRaw is not { } keyScores)
        {
            return;
        }

        csv.Append(index).Append(',').Append(timed.AtSeconds.ToString("F2", CultureInfo.InvariantCulture));
        foreach (MusicalKey key in MusicalKey.All())
        {
            csv.Append(',').Append(keyScores[key].ToString("F6", CultureInfo.InvariantCulture));
        }

        csv.Append('\n');
    }

    private static void WriteWav(string directory, int index, double atSeconds, ReadOnlySpan<float> window, int sampleRate)
    {
        string path = Path.Combine(directory, string.Create(
            CultureInfo.InvariantCulture, $"{index:D4}_{atSeconds:F1}s.wav"));
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1));
        writer.WriteSamples(window.ToArray(), 0, window.Length);
    }

    private static void WriteCsvRow(string directory, int index, string name, double[] values)
    {
        string path = Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"{index:D4}_{name}.csv"));
        File.WriteAllText(path, string.Join(',', values.Select(v => v.ToString("F6", CultureInfo.InvariantCulture))));
    }

    private static string SanitiseFileName(string name)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c));
    }

    private sealed record TrackerStateLine(
        int Index,
        double AtSeconds,
        ListeningState State,
        string? Key,
        double? KeyConfidence,
        bool? KeySettled,
        double? Bpm,
        bool? TempoSettled,
        double LevelDb)
    {
        public static TrackerStateLine From(int index, TimedReading timed) => new(
            index,
            timed.AtSeconds,
            timed.Reading.State,
            timed.Reading.Key?.Key.Name,
            timed.Reading.Key?.Confidence,
            timed.Reading.Key?.IsSettled,
            timed.Reading.Tempo?.Bpm,
            timed.Reading.Tempo?.IsSettled,
            timed.Reading.LevelDb);
    }
}
