// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio.Tags;
using TrayKey.Tray.Analysis;
using TrayKey.Tray.App;

namespace TrayKey.Tray.Batch;

/// <summary>
/// The one folder window the app keeps, and the work behind it, as <see cref="AnalysisHost"/> keeps the song window: made when a folder is
/// chosen, gone when it is closed. Finding, analysing and writing run on pool threads, one job at a time (a new folder stops the one before it
/// and waits for it), and reach the window by posts to the UI thread. Nothing is written but by the window's <i>Write tags</i> button.
/// </summary>
internal sealed class BatchHost(
    AnalysisBindings bindings, AnalysisEngine? engine = null, Action<BatchWindow>? placeForTest = null,
    Func<IWin32Window?, string?>? pickFolder = null)
    : IDisposable
{
    /// <summary>How long quitting waits for the file being written. The write is safe to kill; waiting spares a leftover copy.</summary>
    private static readonly TimeSpan WriteOnQuit = TimeSpan.FromSeconds(30);

    private readonly AnalysisEngine engine = engine ?? AnalysisEngine.Real;
    private readonly Func<IWin32Window?, string?>? pick = pickFolder;
    private BatchWindow? window;
    private CancellationTokenSource? current;
    private Task running = Task.CompletedTask;
    private bool writing;
    private bool picking;

    /// <summary>The window, for the tests.</summary>
    internal BatchWindow? Window => window;

    /// <summary>The task of the work under way or last done, for a test to wait on.</summary>
    internal Task Running => running;

    /// <summary>Asks for a folder and opens it. While tags are being written the window is only brought forward, so that choosing a folder
    /// does not cut the writing short.</summary>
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

        if (writing && !running.IsCompleted && window is { } busy)
        {
            Raise(busy);
            return;
        }

        picking = true;
        string? chosen;
        try
        {
            chosen = (pick ?? ShowFolderDialog)(window is { Visible: true, IsDisposed: false } ? window : null);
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

    /// <summary>Opens the window on <paramref name="folder"/>: finds its songs and analyses them.</summary>
    public void Open(string folder)
    {
        BatchWindow shown = WindowToShow();
        (CancellationTokenSource stop, CancellationTokenSource? previous, Task before) = Begin(writes: false);
        shown.ShowScanning(folder);
        Raise(shown);
        running = Task.Run(() => AnalyseAsync(folder, stop, shown, before, previous), CancellationToken.None);
    }

    public void ApplyText() => window?.ApplyText();

    /// <summary>A setting the window shows changed (the notation, the accidentals, how sure), or the theme did.</summary>
    public void Sync() => window?.SyncSettings();

    public void Dispose()
    {
        current?.Cancel();
        if (writing)
        {
            running.Wait(WriteOnQuit);
        }

        window?.Dispose();
        window = null;
        current?.Dispose();
        current = null;
    }

    private static string? ShowFolderDialog(IWin32Window? owner)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = Strings.Batch_FolderDialogTitle,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private static void Raise(BatchWindow shown)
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

    /// <summary>Stops the work before and gives the next its token, and what it has to wait for and then dispose.</summary>
    private (CancellationTokenSource Stop, CancellationTokenSource? Previous, Task Before) Begin(bool writes)
    {
        CancellationTokenSource? previous = current;
        previous?.Cancel();
        current = new CancellationTokenSource();
        writing = writes;
        return (current, previous, running);
    }

    private BatchWindow WindowToShow()
    {
        if (window is { } open)
        {
            return open;
        }

        var created = new BatchWindow(bindings);
        created.WriteRequested += (_, _) => WriteTags();
        created.CancelRequested += (_, _) => current?.Cancel();
        created.FormClosed += (_, _) =>
        {
            current?.Cancel();
            window = null;
            created.Dispose();
        };
        window = created;
        placeForTest?.Invoke(created);
        return created;
    }

    private void WriteTags()
    {
        if (window is not { Phase: BatchPhase.Idle } shown)
        {
            return;
        }

        IReadOnlyList<(int Index, string Path, TagValues Wanted)> jobs = shown.WriteJobs();
        if (jobs.Count == 0)
        {
            return;
        }

        bool replace = shown.ReplaceExisting;
        (CancellationTokenSource stop, CancellationTokenSource? previous, Task before) = Begin(writes: true);
        shown.ShowWriting(jobs.Count);
        running = Task.Run(() => WriteAsync(jobs, replace, stop, shown, before, previous), CancellationToken.None);
    }

    private async Task AnalyseAsync(
        string folder, CancellationTokenSource run, BatchWindow shown, Task before, CancellationTokenSource? previous)
    {
        // Taken now: once a later run has waited for this one it disposes the source, and a disposed source gives no token.
        CancellationToken token = run.Token;
        await before.ConfigureAwait(false);
        previous?.Dispose();
        try
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            IReadOnlyList<string> paths = BatchFolder.Songs(folder, token);
            BatchFile[] files = [.. paths.Select(path => new BatchFile(path, Path.GetRelativePath(folder, path)))];
            Tell(run, shown, () => shown.ShowFiles(files));
            await BatchRunner.AnalyseAllAsync(
                paths, engine, bindings.MakeKeyAndTempoParts,
                index => Tell(run, shown, () => shown.FileStarted(index)),
                (index, result) => Tell(run, shown, () => shown.FileAnalysed(index, result)),
                bindings.Log, token).ConfigureAwait(false);
            Tell(run, shown, shown.AnalysisEnded);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Tell(run, shown, shown.AnalysisEnded);
        }
        catch (Exception exception)
        {
            bindings.Log("folder", $"a folder could not be read: {AnalysisFailure.Describe(exception)}");
            Tell(run, shown, shown.ShowFolderUnreadable);
        }
    }

    private async Task WriteAsync(
        IReadOnlyList<(int Index, string Path, TagValues Wanted)> jobs, bool replace, CancellationTokenSource run, BatchWindow shown,
        Task before, CancellationTokenSource? previous)
    {
        CancellationToken token = run.Token;
        await before.ConfigureAwait(false);
        previous?.Dispose();
        try
        {
            BatchRunner.WriteAll(
                jobs, replace, (index, result) => Tell(run, shown, () => shown.FileWritten(index, result)), bindings.Log, token);
        }
        finally
        {
            Tell(run, shown, shown.WritingEnded);
        }
    }

    /// <summary>Does <paramref name="action"/> on the UI thread if <paramref name="run"/> is still the work the window is waiting for. A
    /// cancelled run still is: what it finished before it stopped is true.</summary>
    private void Tell(CancellationTokenSource run, BatchWindow shown, Action action) =>
        UiThread.Post(shown, () =>
        {
            if (ReferenceEquals(current, run) && window == shown)
            {
                action();
            }
        });
}
