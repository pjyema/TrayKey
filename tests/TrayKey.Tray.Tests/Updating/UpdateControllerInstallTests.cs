// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;

namespace TrayKey.Tray.Tests;

/// <summary>What the update controller does once there is a prompt: what it offers, what a skip and a later do, and every way a download and the
/// hand-off to Setup can end. The checker, downloader, prompt and the starting of Setup are fakes: no network, no window, no process.</summary>
public sealed class UpdateControllerInstallTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly Rig rig = new();

    public void Dispose() => rig.Dispose();

    private static ReleaseInfo Release(string version)
    {
        string name = $"TrayKey-{version}-setup.exe";
        var installer = new ReleaseAsset(name, ReleaseLinks.DownloadFor("v" + version, name)!, 1000);
        return new ReleaseInfo(version, ReleaseLinks.PageFor("v" + version)!, "notes", installer, null);
    }

    private sealed class ManualTimer : IOneShotTimer
    {
        private Action? elapsed;
        private TaskCompletionSource armed = new();

        public void Arm(TimeSpan delay, Action elapsed)
        {
            this.elapsed = elapsed;
            armed.TrySetResult();
        }

        public void Cancel() => elapsed = null;

        public async Task FireAsync()
        {
            Action due = elapsed ?? throw new InvalidOperationException("nothing is armed");
            armed = new TaskCompletionSource();
            elapsed = null;
            due();
            await armed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeChecker : IUpdateChecker
    {
        public UpdateCheckResult Answer { get; set; } = UpdateCheckResult.UpToDate;

        public Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken cancellationToken) => Task.FromResult(Answer);
    }

    private sealed class Rig : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-install-");

        public Rig(bool withPrompt = true, bool canInstall = true)
        {
            Prompt = new FakeUpdatePrompt();
            Updates = Path.Combine(directory.FullName, "updates");
            AppFolder = Path.Combine(directory.FullName, "app") + Path.DirectorySeparatorChar;
            UpdateInstallation? installation = withPrompt
                ? new UpdateInstallation(
                    Downloader, Prompt, new UpdateHandOff(info =>
                    {
                        Started.Add(info);
                        return StartSucceeds;
                    }, Log.Add), Updates, AppFolder, action => action(), canInstall)
                : null;
            Controller = new UpdateController(
                Checker, "1.0.1", () => Settings, change => Settings = change(Settings), () => Start, Timer, Log.Add, installation);
            Controller.AvailableChanged += (_, release) => Available.Add(release?.Version);
            Controller.Told += (_, result) => Told.Add(result);
            Controller.QuitRequested += (_, _) => Quits++;
            Controller.ReleasePageRequested += (_, release) => Pages.Add(release.Version);
        }

        public FakeUpdatePrompt Prompt { get; }

        public FakeUpdateDownloader Downloader { get; } = new();

        public FakeChecker Checker { get; } = new();

        public ManualTimer Timer { get; } = new();

        public UpdateController Controller { get; }

        public TraySettings Settings { get; set; } = new();

        public string Updates { get; }

        public string AppFolder { get; }

        public bool StartSucceeds { get; set; } = true;

        public List<ProcessStartInfo> Started { get; } = [];

        public List<string?> Available { get; } = [];

        public List<UpdateCheckResult> Told { get; } = [];

        public List<string> Pages { get; } = [];

        public List<string> Log { get; } = [];

        public int Quits { get; private set; }

        public async Task<UpdateCheckResult> LookAsync(string newer = "1.5.0")
        {
            Checker.Answer = UpdateCheckResult.Newer(Release(newer));
            return await Controller.CheckNowAsync();
        }

        public void Dispose()
        {
            Controller.Dispose();
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ALookTheyAskedFor_OffersTheNewVersionInThePrompt_InsteadOfAToast()
    {
        await rig.LookAsync();

        Assert.Equal(["offer 1.5.0 install"], rig.Prompt.Calls);
        Assert.Empty(rig.Told);
        Assert.Equal("1.5.0", rig.Controller.Available!.Version);
        Assert.Equal("1.5.0", rig.Settings.AnnouncedUpdateVersion);
    }

    [Fact]
    public async Task ALookTheyAskedFor_StillTells_WhenThereIsNothingNewer()
    {
        rig.Checker.Answer = UpdateCheckResult.UpToDate;

        await rig.Controller.CheckNowAsync();

        Assert.Empty(rig.Prompt.Calls);
        Assert.Equal(UpdateOutcome.UpToDate, Assert.Single(rig.Told).Outcome);
    }

    [Fact]
    public async Task WithoutAPrompt_ANewVersionIsAnnouncedAsItAlwaysWas()
    {
        using var plain = new Rig(withPrompt: false);

        await plain.LookAsync();

        Assert.Equal("1.5.0", Assert.Single(plain.Told).Release!.Version);
        Assert.False(plain.Controller.OfferAvailable());
    }

    [Fact]
    public async Task ACopyThatSetupDidNotInstall_IsOfferedWithoutInstall()
    {
        using var unpacked = new Rig(canInstall: false);

        await unpacked.LookAsync();

        Assert.Equal(["offer 1.5.0 page-only"], unpacked.Prompt.Calls);
    }

    [Fact]
    public async Task AnAutomaticLook_AnnouncesOnce_AndOpensNoWindow()
    {
        rig.Checker.Answer = UpdateCheckResult.Newer(Release("1.5.0"));
        rig.Controller.Reschedule();

        await rig.Timer.FireAsync();

        Assert.Equal("1.5.0", Assert.Single(rig.Told).Release!.Version);
        Assert.Empty(rig.Prompt.Calls);
        Assert.Equal(["1.5.0"], rig.Available);
    }

    [Fact]
    public async Task ASkippedVersion_IsNotAnnouncedOrOnTheMenu_ByAnAutomaticLook()
    {
        rig.Settings = new TraySettings { SkippedUpdateVersion = "1.5.0" };
        rig.Checker.Answer = UpdateCheckResult.Newer(Release("1.5.0"));
        rig.Controller.Reschedule();

        await rig.Timer.FireAsync();

        Assert.Empty(rig.Told);
        Assert.Empty(rig.Prompt.Calls);
        Assert.Null(rig.Controller.Available);
        Assert.Empty(rig.Available);
        Assert.Null(rig.Settings.AnnouncedUpdateVersion);
    }

    [Fact]
    public async Task ASkippedVersion_IsStillOfferedByALookThePersonAsksFor_AndShownInTheMenu()
    {
        rig.Settings = new TraySettings { SkippedUpdateVersion = "1.5.0" };

        await rig.LookAsync();

        Assert.Equal(["offer 1.5.0 install"], rig.Prompt.Calls);
        Assert.Equal("1.5.0", rig.Controller.Available!.Version);
    }

    [Fact]
    public async Task AVersionNewerThanTheSkippedOne_IsAnnouncedAsUsual()
    {
        rig.Settings = new TraySettings { SkippedUpdateVersion = "1.5.0" };
        rig.Checker.Answer = UpdateCheckResult.Newer(Release("1.6.0"));
        rig.Controller.Reschedule();

        await rig.Timer.FireAsync();

        Assert.Equal("1.6.0", Assert.Single(rig.Told).Release!.Version);
        Assert.Equal("1.6.0", rig.Controller.Available!.Version);
    }

    [Fact]
    public async Task Skipping_RemembersTheVersion_AndTakesItOffTheMenu()
    {
        await rig.LookAsync();

        rig.Prompt.Choose(UpdateChoice.Skip);

        Assert.Equal("1.5.0", rig.Settings.SkippedUpdateVersion);
        Assert.Null(rig.Controller.Available);
        Assert.Equal(["1.5.0", null], rig.Available);
        Assert.False(rig.Controller.OfferAvailable());
    }

    [Fact]
    public async Task Later_ChangesNothing_AndTheMenuItemStays()
    {
        await rig.LookAsync();
        TraySettings before = rig.Settings;

        rig.Prompt.Choose(UpdateChoice.Later);

        Assert.Equal(before, rig.Settings);
        Assert.Equal("1.5.0", rig.Controller.Available!.Version);
        Assert.Equal(["offer 1.5.0 install"], rig.Prompt.Calls);
    }

    [Fact]
    public async Task TheMenuItem_OffersTheKnownVersionAgain()
    {
        await rig.LookAsync();
        rig.Prompt.Choose(UpdateChoice.Later);

        Assert.True(rig.Controller.OfferAvailable());

        Assert.Equal(["offer 1.5.0 install", "offer 1.5.0 install"], rig.Prompt.Calls);
    }

    [Fact]
    public async Task TheReleasePage_IsAskedFor_ForTheVersionOnOffer()
    {
        await rig.LookAsync();

        rig.Prompt.Choose(UpdateChoice.OpenReleasePage);

        Assert.Equal(["1.5.0"], rig.Pages);
    }

    [Fact]
    public async Task Installing_DownloadsChecksAndStartsSetup_ThenAsksTheAppToQuit()
    {
        await rig.LookAsync();

        await rig.Controller.InstallAsync();

        Assert.Equal(["offer 1.5.0 install", "downloading 0", "downloading 47", "downloading 100", "verifying", "closing"], rig.Prompt.Calls);
        Assert.Equal(1, rig.Quits);
        Assert.Equal("1.5.0", rig.Settings.PendingUpdateVersion);
        ProcessStartInfo setup = Assert.Single(rig.Started);
        Assert.Equal(Path.Combine(rig.Updates, "1.5.0", "TrayKey-1.5.0-setup.exe"), setup.FileName);
        Assert.Equal(SetupArguments.For(rig.AppFolder, Path.Combine(rig.Updates, "setup.log")), setup.Arguments);
        Assert.True(File.Exists(setup.FileName));
    }

    [Fact]
    public async Task TheDownloader_IsGivenTheVersionsOwnFolder_AndAToken()
    {
        await rig.LookAsync();

        await rig.Controller.InstallAsync();

        Assert.Equal(1, rig.Downloader.Calls);
        Assert.Equal(Path.Combine(rig.Updates, "1.5.0"), rig.Downloader.Folder);
        Assert.True(rig.Downloader.Token.CanBeCanceled);
    }

    [Fact]
    public async Task ChoosingInstall_StartsTheDownload()
    {
        await rig.LookAsync();

        rig.Prompt.Choose(UpdateChoice.Install);
        await SpinUntilAsync(() => rig.Quits == 1);

        Assert.Equal(1, rig.Downloader.Calls);
    }

    private static async Task SpinUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task ManyReports_ReachThePrompt_OncePerWholePercent()
    {
        await rig.LookAsync();
        rig.Downloader.Instead = async (progress, token) =>
        {
            for (long received = 1; received <= 2000; received++)
            {
                progress.Report(new DownloadProgress(received, 2000));
            }

            return await Task.FromResult<UpdateDownload?>(UpdateDownload.Failed(DownloadOutcome.NetworkFailed));
        };

        await rig.Controller.InstallAsync();

        Assert.Equal(1 + 100, rig.Prompt.Calls.Count(call => call.StartsWith("downloading", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task CancellingADownload_DeletesWhatArrived_AndReturnsToTheOffer()
    {
        await rig.LookAsync();
        var running = new TaskCompletionSource();
        rig.Downloader.Instead = async (_, token) =>
        {
            Directory.CreateDirectory(Path.Combine(rig.Updates, "1.5.0"));
            await File.WriteAllTextAsync(Path.Combine(rig.Updates, "1.5.0", "x.partial"), "half", token);
            running.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            catch (OperationCanceledException)
            {
                // Cancelling is the answer.
            }

            return UpdateDownload.Failed(DownloadOutcome.Cancelled);
        };

        Task install = rig.Controller.InstallAsync();
        await running.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        rig.Prompt.Choose(UpdateChoice.Cancel);
        await install;

        Assert.Equal("offer 1.5.0 install", rig.Prompt.Calls[^1]);
        Assert.Equal(0, rig.Quits);
        Assert.Empty(rig.Started);
        Assert.False(Directory.Exists(Path.Combine(rig.Updates, "1.5.0")));
        Assert.Null(rig.Settings.PendingUpdateVersion);
    }

    [Theory]
    [InlineData(DownloadOutcome.NetworkFailed, "DownloadStopped")]
    [InlineData(DownloadOutcome.DiskFailed, "DownloadStopped")]
    [InlineData(DownloadOutcome.ChecksumMissing, "ChecksumFailed")]
    [InlineData(DownloadOutcome.ChecksumMismatch, "ChecksumFailed")]
    [InlineData(DownloadOutcome.NoInstaller, "SetupNotStarted")]
    public async Task ADownloadThatFails_SaysWhy_LeavesNothingOnDisk_AndStartsNothing(DownloadOutcome outcome, string failure)
    {
        await rig.LookAsync();
        rig.Downloader.Instead = (_, _) =>
        {
            Directory.CreateDirectory(Path.Combine(rig.Updates, "1.5.0"));
            return Task.FromResult<UpdateDownload?>(UpdateDownload.Failed(outcome));
        };

        await rig.Controller.InstallAsync();

        Assert.Equal($"failed {failure}", rig.Prompt.Calls[^1]);
        Assert.Equal(0, rig.Quits);
        Assert.Empty(rig.Started);
        Assert.False(Directory.Exists(Path.Combine(rig.Updates, "1.5.0")));
        Assert.Null(rig.Settings.PendingUpdateVersion);
    }

    [Fact]
    public async Task ADownloaderThatThrows_IsAFailedDownload_NotACrash()
    {
        await rig.LookAsync();
        rig.Downloader.Instead = (_, _) => throw new InvalidOperationException("broken");

        await rig.Controller.InstallAsync();

        Assert.Equal("failed DownloadStopped", rig.Prompt.Calls[^1]);
        Assert.Contains(rig.Log, line => line.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADownloaderThatReturnsNothing_IsAFailedDownload()
    {
        await rig.LookAsync();
        rig.Downloader.Instead = (_, _) => Task.FromResult<UpdateDownload?>(null);

        await rig.Controller.InstallAsync();

        Assert.Equal("failed DownloadStopped", rig.Prompt.Calls[^1]);
    }

    [Fact]
    public async Task TryingAgainAfterAFailure_DownloadsAgain()
    {
        await rig.LookAsync();
        rig.Downloader.Instead = (_, _) => Task.FromResult<UpdateDownload?>(UpdateDownload.Failed(DownloadOutcome.NetworkFailed));
        await rig.Controller.InstallAsync();
        rig.Downloader.Instead = null;

        await rig.Controller.InstallAsync();

        Assert.Equal(2, rig.Downloader.Calls);
        Assert.Equal(1, rig.Quits);
        Assert.Equal("closing", rig.Prompt.Calls[^1]);
    }

    [Fact]
    public async Task AFileChangedBetweenTheDownloadAndTheHandOff_IsRefused_AndDeleted()
    {
        await rig.LookAsync();
        rig.Downloader.Tamper = path => File.WriteAllText(path, "swapped");

        await rig.Controller.InstallAsync();

        Assert.Equal("failed ChecksumFailed", rig.Prompt.Calls[^1]);
        Assert.Empty(rig.Started);
        Assert.Equal(0, rig.Quits);
        Assert.Null(rig.Settings.PendingUpdateVersion);
        Assert.False(Directory.Exists(Path.Combine(rig.Updates, "1.5.0")));
    }

    [Fact]
    public async Task SetupThatWillNotStart_LeavesTheAppRunning_WithNothingPending()
    {
        await rig.LookAsync();
        rig.StartSucceeds = false;

        await rig.Controller.InstallAsync();

        Assert.Equal("failed SetupNotStarted", rig.Prompt.Calls[^1]);
        Assert.Equal(0, rig.Quits);
        Assert.Null(rig.Settings.PendingUpdateVersion);
        Assert.False(Directory.Exists(Path.Combine(rig.Updates, "1.5.0")));
    }

    [Fact]
    public async Task ACopyThatSetupDidNotInstall_CannotInstall_AndNothingIsDownloaded()
    {
        using var unpacked = new Rig(canInstall: false);
        await unpacked.LookAsync();

        await unpacked.Controller.InstallAsync();

        Assert.Equal("failed NotInstalledCopy", unpacked.Prompt.Calls[^1]);
        Assert.Equal(0, unpacked.Downloader.Calls);
    }

    [Fact]
    public async Task AReleaseWithNoSetupProgram_IsNotDownloaded()
    {
        rig.Checker.Answer = UpdateCheckResult.Newer(new ReleaseInfo("1.5.0", ReleaseLinks.PageFor("v1.5.0")!, "notes", null, null));
        await rig.Controller.CheckNowAsync();

        await rig.Controller.InstallAsync();

        Assert.Equal("failed SetupNotStarted", rig.Prompt.Calls[^1]);
        Assert.Equal(0, rig.Downloader.Calls);
    }

    [Fact]
    public async Task WhileOneUpdateIsInstalling_AnotherRequestDoesNothing()
    {
        await rig.LookAsync();
        var running = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        rig.Downloader.Instead = async (_, _) =>
        {
            running.SetResult();
            await release.Task;
            return UpdateDownload.Failed(DownloadOutcome.NetworkFailed);
        };
        Task first = rig.Controller.InstallAsync();
        await running.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await rig.Controller.InstallAsync();
        Assert.True(rig.Controller.OfferAvailable());
        release.SetResult();
        await first;

        Assert.Equal(1, rig.Downloader.Calls);
        Assert.Equal(1, rig.Prompt.Calls.Count(call => call.StartsWith("offer", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AfterDispose_TheControllerNoLongerHearsThePrompt_AndAnAbandonedDownloadIsStopped()
    {
        await rig.LookAsync();
        var running = new TaskCompletionSource();
        rig.Downloader.Instead = async (_, token) =>
        {
            running.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            catch (OperationCanceledException)
            {
                // The app is closing.
            }

            return UpdateDownload.Failed(DownloadOutcome.Cancelled);
        };
        Task install = rig.Controller.InstallAsync();
        await running.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        rig.Controller.Dispose();
        await install;

        Assert.Equal(0, rig.Prompt.Subscribers);
        Assert.Equal("downloading 0", rig.Prompt.Calls[^1]);
        Assert.Equal(0, rig.Quits);
    }

    [Fact]
    public void AStartAfterTheUpdate_TellsOnce_ClearsWhatWasPending_AndTheDownloads()
    {
        Directory.CreateDirectory(Path.Combine(rig.Updates, "1.0.1"));
        File.WriteAllText(Path.Combine(rig.Updates, "1.0.1", "TrayKey-1.0.1-setup.exe"), "x");
        File.WriteAllText(Path.Combine(rig.Updates, "setup.log"), "log");
        rig.Settings = new TraySettings { PendingUpdateVersion = "1.0.1" };

        rig.Controller.ReportPendingUpdate();
        rig.Controller.ReportPendingUpdate();

        Assert.Equal(["updated 1.0.1"], rig.Prompt.Calls);
        Assert.Null(rig.Settings.PendingUpdateVersion);
        Assert.False(Directory.Exists(rig.Updates));
    }

    [Fact]
    public void AStartThatIsNotTheUpdate_SaysItDidNotInstall_AndKeepsSetupsLogToRead()
    {
        Directory.CreateDirectory(Path.Combine(rig.Updates, "1.5.0"));
        File.WriteAllText(Path.Combine(rig.Updates, "1.5.0", "TrayKey-1.5.0-setup.exe"), "x");
        File.WriteAllText(Path.Combine(rig.Updates, "setup.log"), "log");
        rig.Settings = new TraySettings { PendingUpdateVersion = "1.5.0" };

        rig.Controller.ReportPendingUpdate();

        Assert.Equal(["did-not-install 1.5.0"], rig.Prompt.Calls);
        Assert.Null(rig.Settings.PendingUpdateVersion);
        Assert.True(File.Exists(Path.Combine(rig.Updates, "setup.log")));
        Assert.False(Directory.Exists(Path.Combine(rig.Updates, "1.5.0")));
        Assert.Contains(
            rig.Log, line => line.Contains("1.5.0", StringComparison.Ordinal) && line.Contains("did not install", StringComparison.Ordinal));
    }

    [Fact]
    public void AStartWithNothingPending_SaysNothing_ButStillClearsAStaleDownload()
    {
        Directory.CreateDirectory(Path.Combine(rig.Updates, "1.4.0"));
        File.WriteAllText(Path.Combine(rig.Updates, "1.4.0", "x.partial"), "x");

        rig.Controller.ReportPendingUpdate();

        Assert.Empty(rig.Prompt.Calls);
        Assert.False(Directory.Exists(rig.Updates));
    }

    [Fact]
    public void WithoutAPrompt_TheAftermathIsLeftAlone()
    {
        using var plain = new Rig(withPrompt: false);
        plain.Settings = new TraySettings { PendingUpdateVersion = "1.5.0" };

        plain.Controller.ReportPendingUpdate();

        Assert.Equal("1.5.0", plain.Settings.PendingUpdateVersion);
    }
}
