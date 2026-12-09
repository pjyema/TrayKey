// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public sealed class CachingKeyDetectorTests : IDisposable
{
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-cache-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public void AWindowSeenTwice_IsAnalysedOnce_AndAnswersTheSame()
    {
        var fake = new FakeKeyDetector();
        using var cache = new CachingKeyDetector(fake, directory.FullName);
        float[] audio = fake.Encode(CMajor, 5);

        Assert.True(cache.TryAnalyze(audio, out KeyScores? first));
        Assert.True(cache.TryAnalyze(audio, out KeyScores? second));

        Assert.Equal(1, fake.Calls);
        Assert.Equal((1, 1), (cache.Hits, cache.Misses));
        Assert.Equal(first!.AsSpan().ToArray(), second!.AsSpan().ToArray());
    }

    [Fact]
    public void Answers_SurviveAcrossInstances()
    {
        float[] audio = new FakeKeyDetector().Encode(AMinor, 5);
        float[] expected;

        var firstRun = new FakeKeyDetector();
        using (var cache = new CachingKeyDetector(firstRun, directory.FullName))
        {
            Assert.True(cache.TryAnalyze(audio, out KeyScores? scores));
            expected = scores!.AsSpan().ToArray();
        }

        var secondRun = new FakeKeyDetector();
        using (var cache = new CachingKeyDetector(secondRun, directory.FullName))
        {
            Assert.Equal(1, cache.Loaded);
            Assert.True(cache.TryAnalyze(audio, out KeyScores? scores));
            Assert.Equal(expected, scores!.AsSpan().ToArray());
        }

        Assert.Equal(0, secondRun.Calls);
    }

    [Fact]
    public void ParallelWorkers_WriteTheirOwnFiles_AndEveryLaterRunReadsThemAll()
    {
        float[] cMajor = new FakeKeyDetector().Encode(CMajor, 5);
        float[] aMinor = new FakeKeyDetector().Encode(AMinor, 5);

        // Two workers of one run, open at the same time: neither refuses the other.
        var first = new FakeKeyDetector();
        var second = new FakeKeyDetector();
        using (var worker0 = new CachingKeyDetector(first, directory.FullName, worker: 0))
        using (var worker1 = new CachingKeyDetector(second, directory.FullName, worker: 1))
        {
            Assert.True(worker0.TryAnalyze(cMajor, out _));
            Assert.True(worker1.TryAnalyze(aMinor, out _));
        }

        Assert.Equal(2, directory.GetFiles("*.readings").Length);

        // A later run, with one worker or with several, knows both answers and asks the detector for neither.
        var later = new FakeKeyDetector();
        using (var single = new CachingKeyDetector(later, directory.FullName))
        {
            Assert.Equal(2, single.Loaded);
            Assert.True(single.TryAnalyze(cMajor, out _));
            Assert.True(single.TryAnalyze(aMinor, out _));
        }

        var laterWorker = new FakeKeyDetector();
        using (var worker3 = new CachingKeyDetector(laterWorker, directory.FullName, worker: 3))
        {
            Assert.Equal(2, worker3.Loaded);
            Assert.True(worker3.TryAnalyze(aMinor, out _));
        }

        Assert.Equal(0, later.Calls);
        Assert.Equal(0, laterWorker.Calls);
    }

    [Fact]
    public void NoReading_IsRemembered_SoASilentWindowIsNotAnalysedAgain()
    {
        var fake = new FakeKeyDetector();
        using var cache = new CachingKeyDetector(fake, directory.FullName);
        float[] silence = new float[5000];

        Assert.False(cache.TryAnalyze(silence, out KeyScores? first));
        Assert.False(cache.TryAnalyze(silence, out KeyScores? second));

        Assert.Null(first);
        Assert.Null(second);
        Assert.Equal(1, fake.Calls);
    }

    [Fact]
    public void ADetectorWithAnotherIdentity_DoesNotShareReadings()
    {
        var fake = new FakeKeyDetector(identity: "fake one");
        var other = new FakeKeyDetector(identity: "fake two");
        float[] audio = fake.Encode(CMajor, 5);

        using (var cache = new CachingKeyDetector(fake, directory.FullName))
        {
            cache.TryAnalyze(audio, out _);
        }

        using (var cache = new CachingKeyDetector(other, directory.FullName))
        {
            Assert.Equal(0, cache.Loaded);
            cache.TryAnalyze(audio, out _);
        }

        Assert.Equal(1, other.Calls);
        Assert.Equal(2, directory.GetFiles().Length);
    }

    [Fact]
    public void ATornLastRecord_IsDropped_AndLaterRecordsStayAligned()
    {
        var fake = new FakeKeyDetector();
        float[] first = fake.Encode(CMajor, 5);
        float[] second = fake.Encode(AMinor, 5);
        float[] third = fake.Encode(KeyNotation.Parse("G major"), 5);

        using (var cache = new CachingKeyDetector(fake, directory.FullName))
        {
            cache.TryAnalyze(first, out _);
            cache.TryAnalyze(second, out _);
        }

        // A run killed mid-write leaves part of a record behind.
        string path = directory.GetFiles().Single().FullName;
        using (var stream = new FileStream(path, FileMode.Append))
        {
            stream.Write(new byte[40]);
        }

        using (var cache = new CachingKeyDetector(fake, directory.FullName))
        {
            Assert.Equal(2, cache.Loaded);
            cache.TryAnalyze(third, out _);
        }

        using (var cache = new CachingKeyDetector(fake, directory.FullName))
        {
            Assert.Equal(3, cache.Loaded);
        }
    }

    [Fact]
    public void ASecondRunOnTheSameDirectory_SaysWhyItCannotHaveIt()
    {
        var fake = new FakeKeyDetector();
        using var first = new CachingKeyDetector(fake, directory.FullName);

        var refused = Assert.Throws<IOException>(() => new CachingKeyDetector(fake, directory.FullName));

        Assert.Contains("in use by another run", refused.Message);
        Assert.Contains("own copy", refused.Message);
    }

    [Fact]
    public void ReplayingTheSameAudioTwice_IsAnsweredEntirelyFromTheFile_WithTheSameDisplay()
    {
        var fake = new FakeKeyDetector();
        float[] audio = [.. fake.Encode(CMajor, 30), .. fake.Encode(AMinor, 30)];

        using var cache = new CachingKeyDetector(fake, directory.FullName);
        IReadOnlyList<TimedReading> cold = AudioReplay.Run(audio, cache, 15);
        (int hitsBefore, int computed) = (cache.Hits, cache.Misses);
        IReadOnlyList<TimedReading> warm = AudioReplay.Run(audio, cache, 15);

        Assert.True(computed > 0);
        Assert.Equal(computed, cache.Misses);
        Assert.Equal(warm.Count(r => r.Reading.KeyRaw is not null), cache.Hits - hitsBefore);
        Assert.Equal(
            cold.Select(r => (r.AtSeconds, r.Reading.Key?.Key, r.Reading.Key?.Confidence)),
            warm.Select(r => (r.AtSeconds, r.Reading.Key?.Key, r.Reading.Key?.Confidence)));
    }
}
