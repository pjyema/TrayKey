// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public sealed class RollingFileLogTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-log-");

    public void Dispose() => directory.Delete(recursive: true);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [Fact]
    public void AnEvent_IsWrittenAsOneLine_WithTimeCategoryAndMessage()
    {
        var log = new RollingFileLog(directory.FullName, clock: new FixedClock(new DateTimeOffset(2026, 9, 24, 10, 11, 12, 123, TimeSpan.Zero)));

        log.Record("capture", "started on Speakers");

        Assert.Equal(
            ["2026-09-24 10:11:12.123 +00:00 [capture] started on Speakers"],
            File.ReadAllLines(log.FilePath));
    }

    [Fact]
    public void ANullMessageOrEvent_IsRefused_NotDereferenced()
    {
        var log = new RollingFileLog(directory.FullName);

        Assert.Throws<ArgumentNullException>(() => log.Record("capture", null!));
        Assert.Throws<ArgumentNullException>(() => log.Record(null!, "started"));
        Assert.Throws<ArgumentNullException>(() => RollingFileLog.Format(null!));
    }

    [Fact]
    public void AMessageWithLineBreaks_StaysOnOneLine_SoAStackTraceDoesNotBreakTheFile()
    {
        var log = new RollingFileLog(directory.FullName);

        log.Record("crash", "Boom\r\n   at Program.Main()\n   at Runtime.Start()");

        string line = Assert.Single(File.ReadAllLines(log.FilePath));
        Assert.EndsWith("Boom |    at Program.Main() |    at Runtime.Start()", line);
    }

    [Fact]
    public void AtItsSizeCap_TheFileIsMovedAside_SoTheFolderNeverHoldsMoreThanTwo()
    {
        var log = new RollingFileLog(directory.FullName, maxFileBytes: 1024);
        string padding = new('x', 200);

        for (int i = 0; i < 40; i++)
        {
            log.Record("test", $"{i} {padding}");
        }

        string[] files = [.. directory.GetFiles().Select(f => f.Name).Order()];
        Assert.Equal(["traykey.log", "traykey.log.1"], files);
        Assert.All(directory.GetFiles(), f => Assert.True(f.Length <= 1024 + 300, $"{f.Name} is {f.Length} bytes"));
        Assert.Contains("39 ", File.ReadAllText(log.FilePath));   // the newest is in the live file
    }

    [Fact]
    public void Recent_KeepsOnlyTheNewestEvents_OldestFirst()
    {
        var log = new RollingFileLog(directory.FullName, memoryEvents: 3);

        for (int i = 1; i <= 5; i++)
        {
            log.Record("test", $"event {i}");
        }

        Assert.Equal(["event 3", "event 4", "event 5"], log.Recent(10).Select(e => e.Message));
        Assert.Equal(["event 4", "event 5"], log.Recent(2).Select(e => e.Message));
    }

    [Fact]
    public void AWriteThatFails_IsCountedNotThrown_AndTheEventIsStillRemembered()
    {
        // A file where the folder should be: creating the directory fails.
        string blocker = Path.Combine(directory.FullName, "blocked");
        File.WriteAllText(blocker, "not a folder");
        var log = new RollingFileLog(Path.Combine(blocker, "logs"));

        log.Record("test", "cannot be written");

        Assert.Equal(1, log.DroppedWrites);
        Assert.Equal("cannot be written", Assert.Single(log.Recent(5)).Message);
    }

    [Fact]
    public async Task ManyThreadsRecordingAtOnce_LoseNothingAndCorruptNothing()
    {
        var log = new RollingFileLog(directory.FullName, memoryEvents: 1000);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(
            () =>
            {
                for (int i = 0; i < 50; i++)
                {
                    log.Record("test", $"thread {t} event {i}");
                }
            },
            TestContext.Current.CancellationToken)));

        Assert.Equal(400, File.ReadAllLines(log.FilePath).Length);
        Assert.Equal(400, log.Recent(1000).Count);
    }

    [Fact]
    public void TheProfileFolder_IsWrittenAs_UserProfile_InTheFileAndInMemory()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.SkipWhen(string.IsNullOrEmpty(profile), "This account has no profile folder.");
        var log = new RollingFileLog(directory.FullName);

        log.Record("crash", $@"System.IO.IOException: no {profile}\AppData\Local\TrayKey\logs\traykey.log");

        const string expected = @"no %USERPROFILE%\AppData\Local\TrayKey\logs\traykey.log";
        Assert.EndsWith(expected, File.ReadAllLines(log.FilePath).Single(), StringComparison.Ordinal);
        Assert.EndsWith(expected, log.Recent(1).Single().Message, StringComparison.Ordinal);
        Assert.DoesNotContain(profile, File.ReadAllText(log.FilePath), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(@"at X:\people\Ana\src\app.cs", @"X:\people\Ana", @"at %USERPROFILE%\src\app.cs")]
    [InlineData(@"AT x:\PEOPLE\ana\x and X:\people\Ana\y", @"X:\people\Ana", @"AT %USERPROFILE%\x and %USERPROFILE%\y")]
    [InlineData("nothing to hide", @"X:\people\Ana", "nothing to hide")]
    [InlineData("nothing to hide", "", "nothing to hide")]
    public void ProfilePaths_HideTheProfile_InAnyCase_AndWhenThereIsNone(string text, string profile, string expected)
    {
        Assert.Equal(expected, ProfilePaths.Hide(text, profile));
    }
}

public class DiagnosticsReportTests
{
    private static DiagnosticEvent Event(int n) => new(new DateTimeOffset(2026, 9, 24, 10, 0, n, TimeSpan.Zero), "test", $"event {n}");

    [Fact]
    public void TheReport_ListsTheFactsThenTheEvents_AndSaysItNamesNoSong()
    {
        string report = DiagnosticsReport.Format([("Version", "1.2.3"), ("Capture", "Speakers")], [Event(1), Event(2)]);

        Assert.Contains("Version: 1.2.3", report);
        Assert.Contains("Capture: Speakers", report);
        Assert.Contains("Nothing here names a song or an artist", report);
        Assert.True(report.IndexOf("event 1", StringComparison.Ordinal) < report.IndexOf("event 2", StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyTheNewestFiftyEvents_AreIncluded()
    {
        DiagnosticEvent[] events = [.. Enumerable.Range(0, 60).Select(Event)];

        string report = DiagnosticsReport.Format([], events);

        Assert.Contains("Last 50 events", report);
        Assert.DoesNotContain("] event 9" + Environment.NewLine, report);
        Assert.Contains("] event 10", report);
        Assert.Contains("] event 59", report);
    }

    [Fact]
    public void WithNoEvents_TheReportSaysSo()
    {
        Assert.Contains("No events yet.", DiagnosticsReport.Format([("Version", "1")], []));
    }
}

public class SegmentCauseTests
{
    private const int Rate = 1000;

    private static float[] Sound(double seconds) => new FakeKeyDetector(Rate).Encode(KeyNotation.Parse("C major"), seconds);

    [Fact]
    public void AGapInDelivery_IsRecordedAsAGap()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        buffer.Append(Sound(1), 1000);
        buffer.Append(Sound(1), 9000);

        Assert.Equal(SegmentCause.Gap, buffer.LastSegmentCause);
    }

    [Fact]
    public void SoundAfterSilence_IsRecordedAsSilence()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        long now = 0;
        buffer.Append(Sound(1), now += 1000);
        for (int i = 0; i < 20; i++)
        {
            buffer.Append(new float[100], now += 100);
        }

        buffer.Append(Sound(0.1), now + 100);

        Assert.Equal(SegmentCause.Silence, buffer.LastSegmentCause);
    }

    [Fact]
    public void AnExplicitStart_CarriesTheCauseItWasGiven()
    {
        var buffer = new ListeningBuffer(Rate, 15);

        buffer.StartNewSegment(SegmentCause.TrackChange);
        Assert.Equal(SegmentCause.TrackChange, buffer.LastSegmentCause);

        buffer.StartNewSegment();
        Assert.Equal(SegmentCause.Requested, buffer.LastSegmentCause);
    }
}
