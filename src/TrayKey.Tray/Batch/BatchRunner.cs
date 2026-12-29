// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio.Tags;
using TrayKey.Core.Song;
using TrayKey.Tray.Analysis;

namespace TrayKey.Tray.Batch;

/// <summary>The folder window's two jobs, off the UI thread: analysing files, several at a time, and writing tags, one at a time.</summary>
internal static class BatchRunner
{
    /// <summary>How many files are analysed at once: the detectors use one core each, so half the machine's cores, leaving the rest to the
    /// listening and whatever else runs, and at most four, since each song in hand is held in memory whole.</summary>
    public static int Parallelism { get; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    /// <summary>One file, decoded and analysed by the same calls as the song window's (without the stages only that window shows), with the
    /// same limits and the same words for what goes wrong. Throws only when cancelled.</summary>
    public static BatchResult Analyse(
        string path, AnalysisEngine engine, Func<SongAnalyzerParts> parts, Action<string, string> log, CancellationToken cancellation)
    {
        TagValues? tags = AudioFileTags.Read(path);
        try
        {
            float[] samples = engine.Read(path, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (TrayKey.Core.Analysis.SignalLevel.IsSilent(samples))
            {
                return new BatchResult(null, AnalysisProblem.Silent, tags);
            }

            return new BatchResult(engine.KeyAndTempo(samples, AnalysisEngine.SampleRate, parts, cancellation), null, tags);
        }
        catch (Exception exception) when (!cancellation.IsCancellationRequested)
        {
            AnalysisProblem problem = AnalysisFailure.Of(exception);
            if (problem != AnalysisProblem.TooLong)
            {
                log("folder", $"a file was not analysed: {AnalysisFailure.Describe(exception)}");
            }

            return new BatchResult(null, problem, tags);
        }
    }

    /// <summary>Analyses <paramref name="paths"/>, <see cref="Parallelism"/> at a time, telling of each file by its place in the list as it
    /// starts and as it ends (from pool threads). Returns once every file has ended; after a cancellation, without telling of the rest.
    /// </summary>
    public static async Task AnalyseAllAsync(
        IReadOnlyList<string> paths, AnalysisEngine engine, Func<SongAnalyzerParts> parts, Action<int> started, Action<int, BatchResult> ended,
        Action<string, string> log, CancellationToken cancellation)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = Parallelism, CancellationToken = cancellation };
        try
        {
            await Parallel.ForAsync(0, paths.Count, options, (index, token) =>
            {
                started(index);
                ended(index, Analyse(paths[index], engine, parts, log, token));
                return ValueTask.CompletedTask;
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Stopped by the person; what was analysed stays.
        }
    }

    /// <summary>Writes each job's tags in turn. A cancellation is taken between files, never inside one.</summary>
    public static void WriteAll(
        IReadOnlyList<(int Index, string Path, TagValues Wanted)> jobs, bool replaceExisting, Action<int, TagWriteResult> written,
        Action<string, string> log, CancellationToken cancellation)
    {
        foreach ((int index, string path, TagValues wanted) in jobs)
        {
            if (cancellation.IsCancellationRequested)
            {
                return;
            }

            TagWriteResult result = TagWriter.Write(path, wanted, replaceExisting);
            if (result.Outcome is not (TagWriteOutcome.Written or TagWriteOutcome.Unchanged))
            {
                log("folder", $"tags were not written: {result.Outcome} {result.Error}");
            }

            written(index, result);
        }
    }
}
