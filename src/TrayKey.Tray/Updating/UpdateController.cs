// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;
using TrayKey.Tray.App;

namespace TrayKey.Tray.Updating;

/// <summary>Looks for a newer version when the person asks, and by itself when they have left it on: once about a minute after the app starts,
/// then at most once a day, with a one-shot timer, so between two looks nothing in the app is running (<see cref="UpdateSchedule"/>). It knows no
/// window: it says what it found through <see cref="Told"/> and <see cref="AvailableChanged"/>, and keeps the time of the last look and the version
/// it last told of in the settings (through <c>change</c>, a function of the latest settings like every other change). Only one look runs at a
/// time, and a check that fails is a <see cref="UpdateOutcome.CouldNotCheck"/> and never an exception. With an <see cref="UpdateInstallation"/> it
/// also offers what it found and, when the person says so, downloads and starts the update (<c>UpdateController.Install.cs</c>); without one
/// it only announces, as it always did.</summary>
internal sealed partial class UpdateController : IDisposable
{
    private readonly IUpdateChecker checker;
    private readonly string currentVersion;
    private readonly Func<TraySettings> settings;
    private readonly Action<Func<TraySettings, TraySettings>> change;
    private readonly Func<DateTimeOffset> now;
    private readonly IOneShotTimer timer;
    private readonly Action<string> log;
    private readonly UpdateInstallation? installation;
    private readonly CancellationTokenSource stopping = new();
    private Task<UpdateCheckResult>? running;
    private bool disposed;

    public UpdateController(
        IUpdateChecker checker,
        string currentVersion,
        Func<TraySettings> settings,
        Action<Func<TraySettings, TraySettings>> change,
        Func<DateTimeOffset> now,
        IOneShotTimer timer,
        Action<string> log,
        UpdateInstallation? installation = null)
    {
        this.checker = checker;
        this.currentVersion = currentVersion;
        this.settings = settings;
        this.change = change;
        this.now = now;
        this.timer = timer;
        this.log = log;
        this.installation = installation;
        if (installation is not null)
        {
            installation.Prompt.Chosen += OnChosen;
        }
    }

    /// <summary>Raised when the person should hear of a result: after every look they asked for, whatever it found, and after an automatic look only
    /// when it found a version they have not been told of yet.</summary>
    public event EventHandler<UpdateCheckResult>? Told;

    /// <summary>Raised when what is known to be available changes: a newer release was found, or the latest is now known to be no newer.</summary>
    public event EventHandler<ReleaseInfo?>? AvailableChanged;

    /// <summary>The newer release found in this run, until a look finds there is none.</summary>
    public ReleaseInfo? Available { get; private set; }

    /// <summary>Arms (or disarms) the automatic look to match the settings: call it at start and whenever <see cref="TraySettings.CheckForUpdates"/>
    /// changes. With the setting off nothing is armed.</summary>
    public void Reschedule()
    {
        if (disposed)
        {
            return;
        }

        TraySettings current = settings();
        if (!current.CheckForUpdates)
        {
            timer.Cancel();
            return;
        }

        timer.Arm(UpdateSchedule.DelayUntilNext(now(), current.LastUpdateCheck), () => _ = CheckAutomaticallyAsync());
    }

    /// <summary>A look the person asked for. Tells them what it found, newer or not or not at all; a newer version is put to them in the prompt
    /// when there is one (even a version they skipped), and announced otherwise.</summary>
    public async Task<UpdateCheckResult> CheckNowAsync()
    {
        UpdateCheckResult result = await RunAsync();
        if (result.Release is { } release)
        {
            change(current => current with { AnnouncedUpdateVersion = release.Version });
            MakeAvailable(release);
        }

        if (result.Release is null || !Offer(result.Release))
        {
            Told?.Invoke(this, result);
        }

        Reschedule();
        return result;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        if (installation is not null)
        {
            installation.Prompt.Chosen -= OnChosen;
        }

        stopping.Cancel();
        timer.Dispose();
        stopping.Dispose();
    }

    private async Task CheckAutomaticallyAsync()
    {
        if (!settings().CheckForUpdates)
        {
            return;
        }

        UpdateCheckResult result = await RunAsync();
        if (result.Release is { } release && release.Version != settings().AnnouncedUpdateVersion && !IsSkipped(release))
        {
            change(current => current with { AnnouncedUpdateVersion = release.Version });
            Told?.Invoke(this, result);
        }

        Reschedule();
    }

    /// <summary>One look at a time: a second request while one runs gets that one's answer.</summary>
    private async Task<UpdateCheckResult> RunAsync()
    {
        if (disposed)
        {
            return UpdateCheckResult.CouldNotCheck;
        }

        if (running is { } joined)
        {
            return await joined;
        }

        var source = new TaskCompletionSource<UpdateCheckResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        running = source.Task;
        try
        {
            UpdateCheckResult result = await AskAsync();
            source.SetResult(result);
            return result;
        }
        finally
        {
            running = null;
        }
    }

    private async Task<UpdateCheckResult> AskAsync()
    {
        UpdateCheckResult result;
        try
        {
            // On the pool: nothing in the checker may hold the UI thread, however it is written.
            result = await Task.Run(() => checker.CheckAsync(currentVersion, stopping.Token)) ?? UpdateCheckResult.CouldNotCheck;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log($"the update checker failed ({exception.GetType().Name})");
            result = UpdateCheckResult.CouldNotCheck;
        }

        DateTimeOffset at = now();
        change(current => current with { LastUpdateCheck = at });
        log(result.Release is { } found ? $"update check: version {found.Version} is available" : $"update check: {result.Outcome}");
        SetAvailable(result);
        return result;
    }

    private void SetAvailable(UpdateCheckResult result)
    {
        // A skipped version is not on offer from an automatic look; the person's own look puts it back (MakeAvailable).
        ReleaseInfo? known = result.Outcome switch
        {
            UpdateOutcome.NewerAvailable => IsSkipped(result.Release!) ? null : result.Release,
            UpdateOutcome.UpToDate => null,
            _ => Available,
        };

        Know(known);
    }

    private void MakeAvailable(ReleaseInfo release) => Know(release);

    private void Know(ReleaseInfo? known)
    {
        if (known?.Version != Available?.Version)
        {
            Available = known;
            AvailableChanged?.Invoke(this, known);
        }
    }

    private bool IsSkipped(ReleaseInfo release) => string.Equals(settings().SkippedUpdateVersion, release.Version, StringComparison.Ordinal);
}
