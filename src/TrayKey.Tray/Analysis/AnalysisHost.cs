// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Core.Song;
using TrayKey.Tray.App;

namespace TrayKey.Tray.Analysis;

/// <summary>
/// The one analysis window the app keeps, as <see cref="Onboarding.WelcomeHost"/> keeps the welcome: made when a file is opened, brought forward when
/// another is, gone when it is closed, with nothing held on to. <see cref="Open"/> is the one function that opens a file path: every way of
/// choosing a song comes here, so a way to open a link could be added by someone who decides to change the no-network rule. It checks the path,
/// stops any analysis that is running, and starts the analysis of the new file on a background task; the window is told by posts to the UI
/// thread, and only while it is still the one that run belongs to. Only one analysis runs at a time: a new one waits for the old to end after
/// stopping it. The host holds the report of the latest analysis for the window's use, and neither it nor the window holds the audio.
/// </summary>
internal sealed class AnalysisHost(
    AnalysisBindings bindings, AnalysisEngine? engine = null, Action<AnalysisWindow>? placeForTest = null, TimeProvider? time = null,
    Func<bool>? windowsAnimation = null, Func<IWin32Window?, string?>? pickFile = null)
    : IDisposable
{
    private readonly Func<IWin32Window?, string?>? pick = pickFile;
    private readonly AnalysisEngine engine = engine ?? AnalysisEngine.Real;
    private AnalysisWindow? window;
    private Run? current;
    private Task running = Task.CompletedTask;
    private bool picking;

    /// <summary>One analysis: its file, and the token that stops it.</summary>
    private sealed class Run(string path) : IDisposable
    {
        private readonly CancellationTokenSource source = new();

        public string Path { get; } = path;

        public CancellationToken Token => source.Token;

        public void Stop() => source.Cancel();

        public void Dispose() => source.Dispose();
    }

    /// <summary>A song started or stopped playing in the window (the end, closing the window and another song count as stopping): the tray holds
    /// listening while one plays.</summary>
    public event EventHandler<bool>? PlayingChanged;

    internal void NotePlaying(bool playing) => PlayingChanged?.Invoke(this, playing);

    public bool IsOpen => window is not null;

    /// <summary>Whether this copy has the song analyser (see <see cref="AnalysisBindings.Installed"/>).</summary>
    public bool IsInstalled => bindings.Installed();

    /// <summary>Whether an analysis is under way (the window is analysing). Internal for the tests.</summary>
    internal bool IsAnalysing => current is not null && window is { IsAnalysing: true };

    /// <summary>The window, for the tests.</summary>
    internal AnalysisWindow? Window => window;

    /// <summary>The report of the analysis that finished last, or <c>null</c> while one is under way, after an error and once the window is
    /// closed.</summary>
    internal SongReport? Report { get; private set; }

    /// <summary>The task of the analysis under way or last run, for a test to wait on.</summary>
    internal Task Running => running;

    /// <summary>Whether <paramref name="path"/> is a file to analyse: rooted, there, and of a kind the app decodes.</summary>
    internal static bool IsAcceptable(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && File.Exists(path)
        && AudioFileMonoSource.SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Opens the analysis window on <paramref name="path"/> and starts analysing it, stopping the analysis of any file before it. A path
    /// that is not acceptable is refused: the log says so (without the path, which names a track) and nothing else happens.</summary>
    public void Open(string path)
    {
        if (!bindings.Installed())
        {
            bindings.Log("analysis", "a file to open was refused: the song analyser is not installed");
            bindings.NotInstalledNotice();
            return;
        }

        if (!IsAcceptable(path))
        {
            bindings.Log("analysis", "a file to open was refused");
            return;
        }

        current?.Stop();
        AnalysisWindow shown = WindowToShow();
        var run = new Run(path);
        Run? previous = current;
        current = run;
        Report = null;

        shown.ShowAnalysing(path);
        Raise(shown);

        Task before = running;
        running = Task.Run(() => AnalyseAsync(run, shown, before, previous), CancellationToken.None);
    }

    /// <summary>Asks for a song with the file dialog and opens it. A cancelled dialog does nothing. The dialog belongs to the analysis window
    /// when it is open, so it cannot hide behind it, and a second call while it is open does nothing.</summary>
    public void OpenWithPicker()
    {
        if (picking)
        {
            return;
        }

        if (!bindings.Installed())
        {
            bindings.NotInstalledNotice();
            return;
        }

        picking = true;
        string? chosen;
        try
        {
            IWin32Window? owner = window is { Visible: true, IsDisposed: false } ? window : null;
            chosen = (pick ?? ShowFileDialog)(owner);
        }
        finally
        {
            picking = false;
        }

        if (chosen is not null)
        {
            Open(chosen);
        }
    }

    private static string? ShowFileDialog(IWin32Window? owner)
    {
        using var dialog = new OpenFileDialog
        {
            Title = Strings.Analysis_FileDialogTitle,
            Filter = $"{Strings.Analysis_FileFilter}|{Patterns()}",
            CheckFileExists = true,
            Multiselect = false,
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    private static string Patterns() =>
        string.Join(';', AudioFileMonoSource.SupportedExtensions.Order().Select(extension => $"*{extension}"));

    /// <summary>Closes the window if it is open; its analysis is stopped and its report let go.</summary>
    public void Close() => window?.Close();

    public void ApplyText() => window?.ApplyText();

    /// <summary>A setting the window shows changed (the notation, the accidentals, how sure, motion), or the theme did.</summary>
    public void Sync() => window?.SyncSettings();

    public void Dispose()
    {
        current?.Stop();
        window?.Dispose();
        window = null;
        Report = null;
    }

    /// <summary>The window, made if there is none, with its buttons wired to this host.</summary>
    private AnalysisWindow WindowToShow()
    {
        if (window is { } open)
        {
            return open;
        }

        var created = new AnalysisWindow(bindings, time, windowsAnimation);
        created.OpenAnotherRequested += (_, _) => OpenWithPicker();
        created.CancelRequested += (_, _) => Cancel();
        created.FileDropped += (_, path) => Open(path);
        created.PlayingChanged += (_, playingNow) => NotePlaying(playingNow);
        created.FormClosed += (_, _) =>
        {
            current?.Stop();
            current = null;
            Report = null;
            window = null;
            created.Dispose();
        };
        window = created;
        placeForTest?.Invoke(created);
        return created;
    }

    private static void Raise(AnalysisWindow shown)
    {
        if (shown.WindowState == FormWindowState.Minimized)
        {
            shown.WindowState = FormWindowState.Normal;
        }

        if (!shown.Visible)
        {
            shown.Show();
        }

        shown.Activate();
    }

    /// <summary>The person pressed <i>Cancel</i>: the analysis stops and the window says so.</summary>
    private void Cancel()
    {
        current?.Stop();
        window?.ShowProblem(AnalysisProblem.Stopped);
    }

    /// <summary>Runs on a pool thread: waits for the analysis before it to end, reads the file, analyses it and tells the window. Whatever it
    /// finds reaches the window only if this run is still the current one.</summary>
    private async Task AnalyseAsync(Run run, AnalysisWindow shown, Task before, Run? previous)
    {
        try
        {
            await before.ConfigureAwait(false);
        }
        finally
        {
            previous?.Dispose();
        }

        if (run.Token.IsCancellationRequested)
        {
            return;
        }

        try
        {
            Tell(run, shown, () => shown.ShowStage(new SongProgress(SongStage.Reading)));
            float[] samples = engine.Read(run.Path, run.Token);
            run.Token.ThrowIfCancellationRequested();
            Tell(run, shown, () => shown.ShowStage(new SongProgress(SongStage.Reading, Finished: true)));
            if (TrayKey.Core.Analysis.SignalLevel.IsSilent(samples))
            {
                Tell(run, shown, () => shown.ShowProblem(AnalysisProblem.Silent));
                return;
            }

            SongReport found = engine.Analyze(
                samples, AnalysisEngine.SampleRate, bindings.MakeParts, new StageProgress(step => Tell(run, shown, () => shown.ShowStage(step))),
                run.Token);
            Tell(run, shown, () =>
            {
                Report = found;
                shown.ShowReport(found);
            });
        }
        catch (OperationCanceledException) when (run.Token.IsCancellationRequested)
        {
            // Stopped by a new file, Cancel or the window closing; whoever stopped it has said what to show.
        }
        catch (SongTooLongException)
        {
            Tell(run, shown, () => shown.ShowProblem(AnalysisProblem.TooLong));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException
            or System.Runtime.InteropServices.COMException or InvalidDataException or ArgumentException)
        {
            bindings.Log("analysis", $"a file could not be read: {Describe(exception)}");
            Tell(run, shown, () => shown.ShowProblem(AnalysisProblem.Unreadable));
        }
        catch (Exception exception)
        {
            bindings.Log("analysis", $"the analysis failed: {Describe(exception)}");
            Tell(run, shown, () => shown.ShowProblem(AnalysisProblem.Failed));
        }
    }

    /// <summary>What the log says of an error: its kind and code, never its message, which .NET's file errors fill with the song's path.</summary>
    private static string Describe(Exception exception) => $"{exception.GetType().Name} (0x{exception.HResult:X8})";

    /// <summary>Does <paramref name="action"/> on the UI thread if <paramref name="run"/> is still the analysis the window is waiting for.</summary>
    private void Tell(Run run, AnalysisWindow shown, Action action) =>
        UiThread.Post(shown, () =>
        {
            if (ReferenceEquals(current, run) && !run.Token.IsCancellationRequested && window == shown)
            {
                action();
            }
        });

    /// <summary>A progress that does not capture a context: the analyzer reports from the thread that calls it, and <see cref="Tell"/>
    /// posts.</summary>
    private sealed class StageProgress(Action<SongProgress> report) : IProgress<SongProgress>
    {
        public void Report(SongProgress value) => report(value);
    }
}
