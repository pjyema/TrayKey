// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Collections.Concurrent;
using TrayKey.Audio.Tags;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Tray.Tests;

/// <summary>The folder window's work, with no window: each file gets the song window's key and BPM, what goes wrong with one stays with it,
/// cancel stops the rest, and analysing writes nothing. Files are made here; no model or audio device is needed.</summary>
public sealed class BatchRunnerTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("traykey-batch-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private static SongAnalyzerParts Parts() => new(new ChromaTemplateKeyDetector(), new SpectralFluxTempoDetector(), null, null, null, null);

    /// <summary>A chord held over a click, so that both a key and a tempo are found.</summary>
    private static float[] Music(double[] chord, double bpm, int seconds)
    {
        const int Rate = AnalysisEngine.SampleRate;
        int beat = (int)(Rate * 60 / bpm);
        return
        [
            .. Enumerable.Range(0, Rate * seconds).Select(i =>
            {
                double tone = chord.Sum(hz => Math.Sin(2 * Math.PI * hz * i / Rate)) * 0.1;
                double click = i % beat < 400 ? 0.5 * (1 - ((i % beat) / 400.0)) * (i % 2 == 0 ? 1 : -1) : 0;
                return (float)(tone + click);
            }),
        ];
    }

    private string Wave(string name, float[] samples)
    {
        string path = Path.Combine(directory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new NAudio.Wave.WaveFileWriter(path, NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(AnalysisEngine.SampleRate, 1));
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    private static readonly double[] AMinor = [220, 261.63, 329.63];
    private static readonly double[] DMajor = [293.66, 369.99, 440];
    private static readonly string[] Fates = ["long", "broken", "bug", "silent", "fine"];

    [Fact]
    public async Task EveryFile_GetsTheKeyAndBpmTheSongWindowGives_AndNothingIsWritten()
    {
        string[] paths = [Wave("one.wav", Music(AMinor, 120, 30)), Wave("two.wav", Music(DMajor, 90, 40)), Wave("three.wav", Music(AMinor, 140, 25))];
        byte[][] before = [.. paths.Select(File.ReadAllBytes)];
        var found = new ConcurrentDictionary<int, BatchResult>();

        await BatchRunner.AnalyseAllAsync(
            paths, AnalysisEngine.Real, Parts, _ => { }, (index, result) => found[index] = result, (_, _) => { },
            TestContext.Current.CancellationToken);

        for (int i = 0; i < paths.Length; i++)
        {
            float[] samples = AnalysisEngine.Real.Read(paths[i], TestContext.Current.CancellationToken);
            SongReport window = AnalysisEngine.Real.Analyze(
                samples, AnalysisEngine.SampleRate, Parts, null, TestContext.Current.CancellationToken);

            Assert.Null(found[i].Problem);
            Assert.NotNull(window.Key);
            Assert.NotNull(window.Tempo);
            Assert.Equal(window.Key, found[i].Found!.Key);
            Assert.Equal(window.Tempo, found[i].Found!.Tempo);
            Assert.Equal(TagValues.None, found[i].Tags);
            Assert.Equal(before[i], File.ReadAllBytes(paths[i]));
        }
    }

    [Fact]
    public async Task AFileThatFails_SaysWhy_AndTheBatchGoesOn()
    {
        var engine = new AnalysisEngine(
            (path, _) => Path.GetFileNameWithoutExtension(path) switch
            {
                "long" => throw new SongTooLongException(2000),
                "broken" => throw new InvalidDataException("not audio"),
                "bug" => throw new InvalidOperationException("boom"),
                "silent" => new float[AnalysisEngine.SampleRate],
                _ => Music(AMinor, 120, 20),
            },
            SongAnalyzer.Analyze);
        string[] paths = [.. Fates.Select(name => Path.Combine(directory, name + ".mp3"))];
        var found = new ConcurrentDictionary<int, BatchResult>();

        await BatchRunner.AnalyseAllAsync(
            paths, engine, Parts, _ => { }, (index, result) => found[index] = result, (_, _) => { }, TestContext.Current.CancellationToken);

        Assert.Equal(
            [AnalysisProblem.TooLong, AnalysisProblem.Unreadable, AnalysisProblem.Failed, AnalysisProblem.Silent, null],
            Enumerable.Range(0, paths.Length).Select(i => found[i].Problem));
        Assert.NotNull(found[4].Found?.Key);
    }

    [Fact]
    public async Task Cancel_StopsTheFilesUnderWay_AndStartsNoMore()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var engine = new AnalysisEngine(
            (_, cancellation) =>
            {
                cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
                cancellation.ThrowIfCancellationRequested();
                throw new TimeoutException("Cancel did not arrive.");
            },
            SongAnalyzer.Analyze);
        string[] paths = [.. Enumerable.Range(0, 100).Select(i => Path.Combine(directory, $"{i}.mp3"))];
        int started = 0, ended = 0;

        await BatchRunner.AnalyseAllAsync(
            paths, engine, Parts,
            _ =>
            {
                Interlocked.Increment(ref started);
                stop.Cancel();
            },
            (_, _) => Interlocked.Increment(ref ended), (_, _) => { }, stop.Token);

        Assert.InRange(started, 1, BatchRunner.Parallelism);
        Assert.Equal(0, ended);
    }

    [Fact]
    public void TheFolder_GivesItsSongsAndItsSubfolders_AndNothingElse()
    {
        string[] songs = ["b.mp3", "a.FLAC", Path.Combine("sub", "deeper", "c.opus"), Path.Combine("sub", "d.wav")];
        foreach (string name in songs.Concat(["notes.txt", "cover.jpg", Path.Combine("sub", "~traykey-1.tmp"), "e.mp3.traykey-backup"]))
        {
            string path = Path.Combine(directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, []);
        }

        IReadOnlyList<string> found = BatchFolder.Songs(directory, TestContext.Current.CancellationToken);

        Assert.Equal(
            songs.Select(name => Path.Combine(directory, name)).Order(StringComparer.OrdinalIgnoreCase),
            found);
    }

    [Fact]
    public void WhatIsWritten_IsTheChosenNotationAndAWholeNumber_AndNeverAProvisionalValue()
    {
        var key = new KeyEstimate(Key("A minor"), 0.9, 0.95, IsSettled: true, EvidenceSeconds: 15);
        var tempo = new TempoEstimate(127.6, 0.9, IsSettled: true, EvidenceSeconds: 15);

        Assert.Equal(new TagValues("Am", "128"), BatchTags.Wanted(new(key, tempo), KeyNotationStyle.Musical, Accidentals.Automatic));
        Assert.Equal(new TagValues("8A", "128"), BatchTags.Wanted(new(key, tempo), KeyNotationStyle.Camelot, Accidentals.Automatic));
        Assert.Equal(
            TagValues.None,
            BatchTags.Wanted(
                new(key with { IsSettled = false }, tempo with { IsSettled = false }), KeyNotationStyle.Camelot, Accidentals.Automatic));
    }

    private static MusicalKey Key(string name) =>
        KeyNotation.TryParse(name, out MusicalKey key) ? key : throw new InvalidOperationException($"'{name}' is not a key.");
}
