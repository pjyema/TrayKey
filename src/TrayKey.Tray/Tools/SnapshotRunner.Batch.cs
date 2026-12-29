// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio.Tags;
using TrayKey.Core.Song;
using TrayKey.Tray.Analysis;
using TrayKey.Tray.Batch;

namespace TrayKey.Tray.Tools;

/// <content>The folder window, with songs made in code: no files, no audio, no model.</content>
internal static partial class SnapshotRunner
{
    /// <summary>The folder window in two states: part of the way through a folder, and after <i>Write tags</i>.</summary>
    private static void SaveBatchWindows(string folder, bool dark, string theme)
    {
        SaveBatch(Path.Combine(folder, $"batch-analysing-{theme}.png"), dark, window =>
        {
            BatchFile[] files = SampleBatch();
            window.ShowScanning(@"D:\Music\Friday set");
            window.ShowFiles(files);
            foreach ((int index, BatchResult result) in SampleResults().Take(files.Length - 2).Index())
            {
                window.FileAnalysed(index, result);
            }

            window.FileStarted(files.Length - 2);
        });
        SaveBatch(Path.Combine(folder, $"batch-written-{theme}.png"), dark, window =>
        {
            BatchFile[] files = SampleBatch();
            window.ShowScanning(@"D:\Music\Friday set");
            window.ShowFiles(files);
            foreach ((int index, BatchResult result) in SampleResults().Index())
            {
                window.FileAnalysed(index, result);
            }

            window.AnalysisEnded();
            window.ShowWriting(4);
            window.FileWritten(0, new TagWriteResult(TagWriteOutcome.Written, new TagValues("Am", "128")));
            window.FileWritten(1, new TagWriteResult(TagWriteOutcome.InUse, new TagValues(null, null)));
            window.FileWritten(2, new TagWriteResult(TagWriteOutcome.ReadOnly, new TagValues(null, null)));
            window.FileWritten(8, new TagWriteResult(TagWriteOutcome.Written, new TagValues("C#m", "92")));
            window.WritingEnded();
        });
    }

    private static readonly string[] SampleSongs =
    [
        "Strobe.flac", @"Warm-up\Opus.mp3", @"Warm-up\Innerbloom.m4a", "Already done.mp3", "Loop.wav", "Ninety minute mix.mp3",
        "Empty take.ogg", "Green Day - Wake Me Up When September Ends (Live at Wembley Stadium 2010 remastered).opus", "Zurich.mp3",
    ];

    private static BatchFile[] SampleBatch() =>
        [.. SampleSongs.Select(name => new BatchFile(Path.Combine(@"D:\Music\Friday set", name), name))];

    private static IEnumerable<BatchResult> SampleResults()
    {
        static BatchResult Found(string key, double bpm, string? taggedKey = null, string? taggedBpm = null) => new(
            new SongKeyAndTempo(
                new KeyEstimate(Key(key), 0.86, 0.94, IsSettled: true, EvidenceSeconds: 15),
                new TempoEstimate(bpm, 0.9, IsSettled: true, EvidenceSeconds: 15)),
            null, new TagValues(taggedKey, taggedBpm));

        yield return Found("A minor", 128);
        yield return Found("F# minor", 124);
        yield return Found("C major", 122);
        yield return Found("E minor", 126, "Em", "126");
        yield return Found("G major", 100);
        yield return new BatchResult(null, AnalysisProblem.TooLong, TagValues.None);
        yield return new BatchResult(null, AnalysisProblem.Silent, TagValues.None);
        yield return Found("Eb major", 105, "5B");
        yield return Found("C# minor", 92);
    }

    private static void SaveBatch(string path, bool dark, Action<BatchWindow> state)
    {
        using var window = new BatchWindow(AnalysisBindings())
        {
            StartPosition = FormStartPosition.Manual,
            TopMost = true,      // above the backdrop, as the settings window is
        };
        state(window);
        Capture(path, dark, show: origin =>
        {
            window.Location = origin;
            window.Show();
            Pump(200);
            return window;
        }, stageWidth: 2400);
    }
}
