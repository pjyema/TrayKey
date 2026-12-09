// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The one analysis window the tray keeps, and the analysis behind it: which paths it refuses, that a new file stops the one before it,
/// that a closed window leaves no analysis and no report, and what the window is told of each way an analysis can end. A fake engine stands for the
/// decoding and the analyzer, so no audio file, model or device is needed.</summary>
[Collection(WindowsCollection.Name)]
public sealed class AnalysisHostTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "kft-analysis-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> log = [];

    public AnalysisHostTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Song(string name = "Strobe.wav")
    {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, [0]);          // never decoded: the engine is a fake
        return path;
    }

    private AnalysisHost Host(AnalysisEngine engine, Func<IWin32Window?, string?>? pickFile = null) => new(
        new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused, () => throw new InvalidOperationException(),
            (category, message) => log.Add($"{category}: {message}")),
        engine,
        window =>
        {
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(-32000, -32000);
            window.ShowInTaskbar = false;
            window.Opacity = 0;
        },
        new SteppedTime(),
        () => true,
        pickFile);

    private static float[] Music(int seconds = 2) =>
        [.. Enumerable.Range(0, seconds * AnalysisEngine.SampleRate).Select(i => (float)(0.2 * Math.Sin(i * 0.05)))];

    private static AnalysisEngine Engine(
        Func<float[]>? read = null, SongAnalysis? analyse = null, Func<CancellationToken, float[]>? readCancellable = null) => new(
        (_, token) => readCancellable is not null ? readCancellable(token) : (read ?? (() => Music()))(),
        analyse ?? ((_, _, _, progress, _) =>
        {
            progress?.Report(new SongProgress(SongStage.KeyAndTempo));
            return SnapshotRunner.AnalysisReport();
        }));

    /// <summary>Lets the UI thread run what was posted to it, until <paramref name="done"/> or a few seconds have passed.</summary>
    private static void Pump(Func<bool> done)
    {
        for (int waited = 0; !done() && waited < 5000; waited += 10)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }

        Application.DoEvents();
    }

    private AnalysisHost HostWithoutTheAnalyser(AnalysisEngine engine, Action notice, Func<IWin32Window?, string?>? pickFile = null) => new(
        new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused, () => throw new InvalidOperationException(),
            (category, message) => log.Add($"{category}: {message}"))
        {
            Installed = () => false,
            NotInstalledNotice = notice,
        },
        engine, placeForTest: null, time: new SteppedTime(), windowsAnimation: () => true, pickFile: pickFile);

    [Fact]
    public void WithoutTheSongAnalyser_NoWayOfChoosingASongStartsIt_AndThePersonIsToldEachTime()
    {
        int notices = 0, picked = 0, decoded = 0;
        using AnalysisHost host = HostWithoutTheAnalyser(
            Engine(read: () => { decoded++; return Music(); }), () => notices++, _ => { picked++; return Song(); });

        host.Open(Song());
        host.OpenWithPicker();

        Assert.False(host.IsInstalled);
        Assert.False(host.IsOpen);
        Assert.Equal(2, notices);
        Assert.Equal(0, picked);          // the dialog never opens: there is nothing to give the file to
        Assert.Equal(0, decoded);
        Assert.Contains(log, line => line.Contains("not installed", StringComparison.Ordinal));
        Assert.DoesNotContain(log, line => line.Contains(folder, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("")]
    [InlineData("song.wav")]
    [InlineData(@"C:\no-such-folder\song.wav")]
    public void APathThatIsNotAFileIsRefused_NoWindowOpens_AndTheLogSaysSoWithoutThePath(string path)
    {
        using AnalysisHost host = Host(Engine());

        host.Open(path);

        Assert.False(host.IsOpen);
        Assert.Equal(["analysis: a file to open was refused"], log);
    }

    [Fact]
    public void AFileOfAKindTheAppDoesNotDecode_IsRefused()
    {
        using AnalysisHost host = Host(Engine());

        host.Open(Song("notes.txt"));

        Assert.False(host.IsOpen);
        Assert.Single(log);
    }

    [Fact]
    public void AnAnalysis_ReachesTheWindow_AsItsReport_AndTheHostKeepsOnlyThatReport()
    {
        using AnalysisHost host = Host(Engine());

        host.Open(Song());
        Assert.True(host.IsOpen);
        Assert.True(host.Window!.IsAnalysing);
        Pump(() => host.Window!.Report is not null);

        Assert.False(host.Window!.IsAnalysing);
        Assert.NotNull(host.Report);
        Assert.Same(host.Report, host.Window.Report);
        Assert.Equal("Strobe.wav - TrayKey", host.Window.Text);
    }

    [Fact]
    public void ASecondFile_StopsTheFirstAnalysis_AndStartsOnlyOnceTheFirstHasEnded()
    {
        var order = new List<string>();
        var firstStarted = new ManualResetEventSlim();
        SongAnalysis analyse = (samples, _, _, _, token) =>
        {
            string name = samples.Length > AnalysisEngine.SampleRate * 2 ? "first" : "second";
            lock (order)
            {
                order.Add($"{name} started");
            }

            if (name == "first")
            {
                firstStarted.Set();
                token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                lock (order)
                {
                    order.Add($"first stopped: {token.IsCancellationRequested}");
                }

                token.ThrowIfCancellationRequested();
            }

            return SnapshotRunner.AnalysisReport();
        };
        string firstPath = Song("first.wav"), secondPath = Song("second.wav");
        var engine = new AnalysisEngine((path, _) => path == firstPath ? Music(3) : Music(2), analyse);
        using AnalysisHost host = Host(engine);

        host.Open(firstPath);
        Assert.True(firstStarted.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        host.Open(secondPath);
        Pump(() => host.Window!.Report is not null);

        Assert.Equal(["first started", "first stopped: True", "second started"], order);
        Assert.Equal("second.wav - TrayKey", host.Window!.Text);
        Assert.NotNull(host.Report);
    }

    [Fact]
    public void ClosingTheWindow_StopsTheAnalysis_AndLeavesNoWindowAndNoReport()
    {
        var started = new ManualResetEventSlim();
        bool stopped = false;
        AnalysisEngine engine = Engine(analyse: (_, _, _, _, token) =>
        {
            started.Set();
            token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            stopped = token.IsCancellationRequested;
            token.ThrowIfCancellationRequested();
            return SnapshotRunner.AnalysisReport();
        });
        using AnalysisHost host = Host(engine);

        host.Open(Song());
        Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        host.Window!.Close();
        Pump(() => host.Running.IsCompleted);

        Assert.True(stopped);
        Assert.False(host.IsOpen);
        Assert.Null(host.Report);
        Assert.False(host.IsAnalysing);
    }

    [Fact]
    public void ClosingTheWindowWhileTheFileIsRead_CancelsTheRead()
    {
        var started = new ManualResetEventSlim();
        bool stopped = false;
        AnalysisEngine engine = Engine(readCancellable: token =>
        {
            started.Set();
            token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            stopped = token.IsCancellationRequested;
            token.ThrowIfCancellationRequested();
            return Music();
        });
        using AnalysisHost host = Host(engine);

        host.Open(Song());
        Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        host.Window!.Close();
        Pump(() => host.Running.IsCompleted);

        Assert.True(stopped);
        Assert.Null(host.Report);
    }

    [Fact]
    public void AfterTheWindowIsClosed_TheSameHostOpensANewOne()
    {
        using AnalysisHost host = Host(Engine());
        host.Open(Song());
        Pump(() => host.Window!.Report is not null);
        host.Window!.Close();

        host.Open(Song());

        Assert.True(host.IsOpen);
        Assert.Single(Application.OpenForms.OfType<AnalysisWindow>());
    }

    [Fact]
    public void CancelStopsTheAnalysis_AndTheWindowSaysSo_ThenNothingFromItReachesTheWindow()
    {
        var release = new ManualResetEventSlim();
        AnalysisEngine engine = Engine(analyse: (_, _, _, _, token) =>
        {
            release.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            return SnapshotRunner.AnalysisReport();           // a late answer, ignored
        });
        using AnalysisHost host = Host(engine);
        host.Open(Song());

        host.Window!.Loading.CancelButton.PerformClick();
        release.Set();
        Pump(() => host.Running.IsCompleted);

        Assert.Equal(AnalysisProblem.Stopped, host.Window.Problem);
        Assert.Null(host.Window.Report);
        Assert.Null(host.Report);
    }

    [Fact]
    public void ASilentFile_IsTheSilentMessage_NotAnEmptyResult()
    {
        using AnalysisHost host = Host(Engine(read: () => new float[2 * AnalysisEngine.SampleRate]));

        host.Open(Song());
        Pump(() => host.Window!.Problem is not null);

        Assert.Equal(AnalysisProblem.Silent, host.Window!.Problem);
    }

    [Fact]
    public void ASongThatIsTooLong_IsTheTooLongMessage()
    {
        using AnalysisHost host = Host(Engine(analyse: (_, _, _, _, _) => throw new SongTooLongException(2000)));

        host.Open(Song());
        Pump(() => host.Window!.Problem is not null);

        Assert.Equal(AnalysisProblem.TooLong, host.Window!.Problem);
    }

    [Fact]
    public void AFileThatCannotBeRead_IsTheUnreadableMessage_AndTheLogSaysWhyWithoutThePath()
    {
        using AnalysisHost host = Host(Engine(read: () => throw new IOException("the codec is missing")));

        host.Open(Song());
        Pump(() => host.Window!.Problem is not null);

        Assert.Equal(AnalysisProblem.Unreadable, host.Window!.Problem);
        Assert.Equal("analysis: a file could not be read: IOException (0x80131620)", Assert.Single(log));
    }

    [Fact]
    public void WhenTheReaderThrowsAFileNotFound_TheLogNeverHoldsTheTitle()
    {
        string path = Song("Secret Title.mp3");
        using AnalysisHost host = Host(Engine(read: () => throw new FileNotFoundException(null, path)));

        host.Open(path);
        Pump(() => host.Window!.Problem is not null);

        Assert.DoesNotContain(log, line => line.Contains("Secret Title", StringComparison.Ordinal));
        Assert.Contains("FileNotFoundException", Assert.Single(log), StringComparison.Ordinal);
    }

    [Fact]
    public void WhenTheReaderIsDenied_TheLogNeverHoldsTheTitle()
    {
        string path = Song("Secret Title.mp3");
        using AnalysisHost host = Host(Engine(read: () => throw new UnauthorizedAccessException($"Access to the path '{path}' is denied.")));

        host.Open(path);
        Pump(() => host.Window!.Problem is not null);

        Assert.DoesNotContain(log, line => line.Contains("Secret Title", StringComparison.Ordinal));
        Assert.Single(log);
    }

    [Fact]
    public void WhenTheAnalyserFailsWithThePathInItsMessage_TheLogNeverHoldsTheTitle()
    {
        string path = Song("Secret Title.mp3");
        using AnalysisHost host = Host(Engine(analyse: (_, _, _, _, _) => throw new InvalidOperationException(path)));

        host.Open(path);
        Pump(() => host.Window!.Problem is not null);

        Assert.DoesNotContain(log, line => line.Contains("Secret Title", StringComparison.Ordinal));
        Assert.Single(log);
    }

    [Fact]
    public void ACancellationNobodyAskedFor_IsTheFailedMessage_NotAWindowThatWorksForEver()
    {
        using AnalysisHost host = Host(Engine(analyse: (_, _, _, _, _) => throw new OperationCanceledException()));

        host.Open(Song());
        Pump(() => host.Window!.Problem is not null);

        Assert.Equal(AnalysisProblem.Failed, host.Window!.Problem);
    }

    [Fact]
    public void ASilentFile_IsNeverAnalysed()
    {
        int calls = 0;
        using AnalysisHost host = Host(Engine(
            read: () => new float[2 * AnalysisEngine.SampleRate],
            analyse: (_, _, _, _, _) =>
            {
                calls++;
                return SnapshotRunner.AnalysisReport();
            }));

        host.Open(Song());
        Pump(() => host.Window!.Problem is not null);

        Assert.Equal(AnalysisProblem.Silent, host.Window!.Problem);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void TheFileDialog_IsGivenTheOpenWindowAsItsOwner()
    {
        IWin32Window? owner = null;
        using AnalysisHost host = Host(Engine(), pickFile: window =>
        {
            owner = window;
            return null;
        });
        host.Open(Song());
        Pump(() => host.Window!.Report is not null);

        host.OpenWithPicker();

        Assert.Same(host.Window, owner);
    }

    [Fact]
    public void ThePickerCalledAgainWhileItIsOpen_IsNotEnteredTwice()
    {
        int entered = 0;
        AnalysisHost? self = null;
        using AnalysisHost host = Host(Engine(), pickFile: _ =>
        {
            entered++;
            self!.OpenWithPicker();
            return null;
        });
        self = host;

        host.OpenWithPicker();

        Assert.Equal(1, entered);
        host.OpenWithPicker();
        Assert.Equal(2, entered);
    }

    [Fact]
    public void AnAnalysisThatFails_IsTheFailedMessage_NotACrash()
    {
        using AnalysisHost host = Host(Engine(analyse: (_, _, _, _, _) => throw new InvalidOperationException("the model broke")));

        host.Open(Song());
        Pump(() => host.Window!.Problem is not null);

        Assert.Equal(AnalysisProblem.Failed, host.Window!.Problem);
        Assert.Contains("the analysis failed: InvalidOperationException", Assert.Single(log), StringComparison.Ordinal);
    }

    [Fact]
    public void TheStagesTheAnalyzerReports_ReachTheWindowWhileItWorks()
    {
        var reported = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        AnalysisEngine engine = Engine(analyse: (_, _, _, progress, _) =>
        {
            progress!.Report(new SongProgress(SongStage.KeyAndTempo));
            progress.Report(new SongProgress(SongStage.Chords));
            reported.Set();
            release.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            return SnapshotRunner.AnalysisReport();
        });
        using AnalysisHost host = Host(engine);

        host.Open(Song());
        Assert.True(reported.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Pump(() => host.Window!.Stages.StateOf(SongStage.Chords) == ChipState.Working);

        AnalysisWindow shown = host.Window!;
        Assert.Equal(ChipState.Working, shown.Stages.StateOf(SongStage.KeyAndTempo));
        Assert.Equal(ChipState.Working, shown.Stages.StateOf(SongStage.Chords));
        Assert.Equal(ChipState.Waiting, shown.Stages.StateOf(SongStage.Beats));
        release.Set();
        Pump(() => host.Running.IsCompleted);
    }

    [Fact]
    public void AnAnalysisWindowThatIsNotOpen_HoldsNoTaskAndNoWindow()
    {
        using AnalysisHost host = Host(Engine());

        Assert.False(host.IsOpen);
        Assert.False(host.IsAnalysing);
        Assert.True(host.Running.IsCompleted);
        Assert.Null(host.Report);
    }
}
