// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Net;
using TrayKey.Updates;

namespace TrayKey.Tests;

public sealed class UpdateDownloaderTests : IDisposable
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(300);

    private readonly string root = Path.Combine(Path.GetTempPath(), "TrayKeyTests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeReleaseServer server = new();

    private string Folder => Path.Combine(root, "updates", FakeReleaseServer.Version);

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private UpdateDownloader Downloader(TimeSpan? header = null, TimeSpan? stall = null, long cap = UpdateDownloader.MaximumInstallerBytes) =>
        new(() => server.Handler, disposeHandler: false, "1.0.1", header ?? UpdateDownloader.HeaderTimeout,
            stall ?? UpdateDownloader.StallTimeout, cap);

    private Task<UpdateDownload> Download(ReleaseInfo? release = null, RecordingProgress? progress = null,
        CancellationToken cancellation = default) =>
        Downloader().DownloadAsync(release ?? server.Release(), Folder, progress ?? new RecordingProgress(), cancellation);

    private string[] FilesLeft() => Directory.Exists(Folder) ? [.. Directory.GetFiles(Folder).Select(Path.GetFileName).OfType<string>()] : [];

    [Fact]
    public async Task TheSetup_IsFetchedThroughGitHubsRedirectAndCheckedAgainstTheSums()
    {
        UpdateDownload result = await Download(server.Release(FakeReleaseServer.Hex(server.Setup)),
            cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.Ready, result.Outcome);
        Assert.Equal(Path.Combine(Folder, FakeReleaseServer.InstallerName), result.InstallerPath);
        Assert.Equal(FakeReleaseServer.Hex(server.Setup), result.Sha256);
        Assert.Equal("1.5.0", result.Version);
        Assert.Equal(server.Setup, await File.ReadAllBytesAsync(result.InstallerPath!, TestContext.Current.CancellationToken));
        Assert.Equal([FakeReleaseServer.InstallerName], FilesLeft());
        Uri[] asked = [.. server.Handler.Requests.Select(request => request.RequestUri!)];
        Assert.Equal(
            [FakeReleaseServer.SumsUrl, FakeReleaseServer.SumsAsset, FakeReleaseServer.InstallerUrl, FakeReleaseServer.InstallerAsset],
            asked);
    }

    [Fact]
    public async Task Progress_RisesAndEndsAtTheTotal()
    {
        var progress = new RecordingProgress();

        UpdateDownload result = await Download(progress: progress, cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.Ready, result.Outcome);
        Assert.True(progress.Reports.Count > 1);
        Assert.All(progress.Reports, report => Assert.Equal(server.Setup.Length, report.TotalBytes));
        Assert.Equal(progress.Reports.Select(report => report.ReceivedBytes).Order(), progress.Reports.Select(report => report.ReceivedBytes));
        Assert.Equal(progress.Reports.Count, progress.Reports.Select(report => report.ReceivedBytes).Distinct().Count());
        Assert.Equal(new DownloadProgress(server.Setup.Length, server.Setup.Length), progress.Reports[^1]);
    }

    [Fact]
    public async Task TheRequests_CarryOnlyTheAppsNameAndVersion()
    {
        await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(4, server.Handler.Requests.Count);
        foreach (HttpRequestMessage request in server.Handler.Requests)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("TrayKey/1.0.1", request.Headers.UserAgent.ToString());
            Assert.Null(request.Headers.Authorization);
            Assert.Null(request.Content);
            Assert.Equal(["User-Agent"], request.Headers.Select(header => header.Key));
        }
    }

    [Fact]
    public async Task ThreeRedirects_AreFollowed()
    {
        Uri[] hops = [.. Enumerable.Range(1, 2).Select(n => new Uri($"https://objects.githubusercontent.com/hop/{n}"))];
        server.Routes[FakeReleaseServer.InstallerAsset] = () => FakeReleaseServer.Redirect(hops[0]);
        server.Routes[hops[0]] = () => FakeReleaseServer.Redirect(hops[1]);
        server.Routes[hops[1]] = () => FakeReleaseServer.Stream(server.Setup);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.Ready, result.Outcome);
    }

    [Fact]
    public async Task AFourthRedirect_IsRefused()
    {
        Uri[] hops = [.. Enumerable.Range(1, 3).Select(n => new Uri($"https://objects.githubusercontent.com/hop/{n}"))];
        server.Routes[FakeReleaseServer.InstallerAsset] = () => FakeReleaseServer.Redirect(hops[0]);
        server.Routes[hops[0]] = () => FakeReleaseServer.Redirect(hops[1]);
        server.Routes[hops[1]] = () => FakeReleaseServer.Redirect(hops[2]);
        server.Routes[hops[2]] = () => FakeReleaseServer.Stream(server.Setup);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.DoesNotContain(server.Handler.Requests, request => request.RequestUri == hops[2]);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ARedirectBackToTheSameReleaseFile_IsFollowed()
    {
        int asked = 0;
        server.Routes[FakeReleaseServer.InstallerUrl] = () => ++asked == 1
            ? FakeReleaseServer.Redirect(FakeReleaseServer.InstallerAsset)
            : FakeReleaseServer.Stream(server.Setup);
        server.Routes[FakeReleaseServer.InstallerAsset] = () => FakeReleaseServer.Redirect(FakeReleaseServer.InstallerUrl);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.Ready, result.Outcome);
    }

    [Theory]
    [InlineData("http://release-assets.githubusercontent.com/setup?sig=1")]
    [InlineData("https://evil.example/setup")]
    [InlineData("https://release-assets.githubusercontent.com.evil.example/setup")]
    [InlineData("https://user:password@release-assets.githubusercontent.com/setup")]
    [InlineData("https://release-assets.githubusercontent.com:8443/setup")]
    [InlineData("https://release-assets.githubusercontent.com/setup#fragment")]
    [InlineData("//evil.example/setup")]
    [InlineData("https://github.com/pjyema/TrayKey/releases/download/v1.5.0/TrayKey-1.5.0-setup.exe?sig=1")]
    [InlineData("https://github.com/pjyema/TrayKey/releases/download/v1.5.0/TrayKey-1.5.0-win-x64.zip")]
    [InlineData("https://github.com/someone/else/releases/download/v1.5.0/TrayKey-1.5.0-setup.exe")]
    public async Task ARedirectAnywhereElse_IsRefusedWithoutFollowingIt(string location)
    {
        server.Routes[FakeReleaseServer.InstallerUrl] = () => FakeReleaseServer.Redirect(location);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Equal(3, server.Handler.Requests.Count);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ARedirectAnywhereElseForTheSums_IsRefusedToo()
    {
        server.Routes[FakeReleaseServer.SumsUrl] = () => FakeReleaseServer.Redirect("https://evil.example/sums");

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Single(server.Handler.Requests);
    }

    [Fact]
    public async Task ARedirectWithoutALocation_IsRefused()
    {
        server.Routes[FakeReleaseServer.InstallerUrl] = () => new HttpResponseMessage(HttpStatusCode.Found);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
    }

    [Fact]
    public async Task AnAnswerThatIsNeitherTheFileNorARedirect_IsAFailedDownload()
    {
        server.Routes[FakeReleaseServer.InstallerAsset] = () => new HttpResponseMessage(HttpStatusCode.Forbidden);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
    }

    [Fact]
    public async Task AFileShorterThanTheReleaseSays_IsRefusedAndNothingIsKept()
    {
        server.Routes[FakeReleaseServer.InstallerAsset] = () => FakeReleaseServer.Stream(server.Setup[..^1]);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task AFileLongerThanTheReleaseSays_StopsAtTheFirstExtraByte()
    {
        server.Routes[FakeReleaseServer.InstallerAsset] = () => FakeReleaseServer.Stream([.. server.Setup, 0]);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task AnnouncedLengthThatIsNotTheReleasesSize_IsRefusedBeforeAnyByteIsKept()
    {
        server.Routes[FakeReleaseServer.InstallerAsset] = () => FakeReleaseServer.Bytes([.. server.Setup, 0]);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ASizeOverTheCap_IsRefusedWithoutAskingGitHubForTheFile()
    {
        UpdateDownload result = await Downloader(cap: 1000).DownloadAsync(server.Release(size: 1001), Folder, new RecordingProgress(),
            TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Fact]
    public async Task TheCapIsTwoHundredFiftySixMegabytes()
    {
        UpdateDownload result = await Download(server.Release(size: 256L * 1024 * 1024 + 1), cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ASizeThatIsNotPositive_IsRefused(long size)
    {
        UpdateDownload result = await Download(server.Release(size: size), cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Fact]
    public async Task AReleaseWithoutSums_IsNotDownloadedAtAll()
    {
        ReleaseInfo release = server.Release() with { Checksums = null };

        UpdateDownload result = await Download(release, cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.ChecksumMissing, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Fact]
    public async Task SumsWithoutALineForTheSetup_AreChecksumMissing()
    {
        server.Sums = $"{new string('a', 64)}  TrayKey-1.5.0-win-x64.zip\n{new string('b', 64)}  TrayKey-1.5.0-setup.exe.sig\n";

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.ChecksumMissing, result.Outcome);
        Assert.DoesNotContain(server.Handler.Requests, request => request.RequestUri == FakeReleaseServer.InstallerUrl);
    }

    [Fact]
    public async Task SumsThatCannotBeRead_AreChecksumMissing()
    {
        server.Sums = "this is not a list of checksums";
        server.Routes[FakeReleaseServer.SumsAsset] = () => FakeReleaseServer.Bytes([0xFF, 0xFE, 0x00]);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.ChecksumMissing, result.Outcome);
    }

    [Fact]
    public async Task SumsLargerThanFourKilobytes_AreRefused()
    {
        server.Routes[FakeReleaseServer.SumsAsset] = () => FakeReleaseServer.Stream(new byte[UpdateDownloader.MaximumChecksumBytes + 1]);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
    }

    [Fact]
    public async Task ASetupThatIsNotWhatTheSumsSay_IsDeleted()
    {
        server.Sums = $"{new string('0', 64)}  {FakeReleaseServer.InstallerName}\n";

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.ChecksumMismatch, result.Outcome);
        Assert.Null(result.InstallerPath);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ASetupThatIsNotWhatTheApiDigestSays_IsRefusedBeforeItIsFetched()
    {
        UpdateDownload result = await Download(server.Release(new string('1', 64)), cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.ChecksumMismatch, result.Outcome);
        Assert.DoesNotContain(server.Handler.Requests, request => request.RequestUri == FakeReleaseServer.InstallerUrl);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ADigestInUppercase_StillMatchesTheSums()
    {
        UpdateDownload result = await Download(server.Release(FakeReleaseServer.Hex(server.Setup).ToUpperInvariant()),
            cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.Ready, result.Outcome);
    }

    [Fact]
    public async Task AReleaseWithoutASetup_HasNothingToDownload()
    {
        UpdateDownload result = await Download(server.Release() with { Installer = null }, cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NoInstaller, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Theory]
    [InlineData("..\\..\\evil")]
    [InlineData("1.5.0\\..\\..\\evil")]
    [InlineData("not a version")]
    public async Task AVersionThatCouldNameAFileElsewhere_IsRefused(string version)
    {
        ReleaseInfo release = server.Release() with { Version = version };

        UpdateDownload result = await Download(release, cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NoInstaller, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Fact]
    public async Task ASetupWhoseNameIsNotTheVersionsSetup_IsRefused()
    {
        ReleaseInfo release = server.Release();
        release = release with { Installer = release.Installer! with { Name = "TrayKey-1.5.0-win-x64.zip" } };

        UpdateDownload result = await Download(release, cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NoInstaller, result.Outcome);
    }

    [Theory]
    [InlineData("https://evil.example/TrayKey-1.5.0-setup.exe")]
    [InlineData("http://github.com/pjyema/TrayKey/releases/download/v1.5.0/TrayKey-1.5.0-setup.exe")]
    [InlineData("https://github.com/pjyema/TrayKey/releases/download/v1.5.0/TrayKey-1.5.0-setup.exe?token=1")]
    public async Task AnAddressThatIsNotAReleaseFile_IsNeverRequested(string address)
    {
        ReleaseInfo release = server.Release();
        release = release with { Installer = release.Installer! with { DownloadUrl = new Uri(address) } };

        UpdateDownload result = await Download(release, cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Fact]
    public async Task Cancelling_StopsTheDownloadAndDeletesThePartialFile()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var progress = new RecordingProgress { OnReport = _ => cancel.Cancel() };

        UpdateDownload result = await Download(progress: progress, cancellation: cancel.Token);

        Assert.Equal(DownloadOutcome.Cancelled, result.Outcome);
        Assert.Single(progress.Reports);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ATokenCancelledBeforeItStarts_IsACancelledDownload()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        UpdateDownload result = await Download(cancellation: cancel.Token);

        Assert.Equal(DownloadOutcome.Cancelled, result.Outcome);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ABodyThatGoesQuiet_IsAFailedDownloadAfterTheStallLimit_AndLeavesNothing()
    {
        server.Routes[FakeReleaseServer.InstallerAsset] = () => FakeReleaseServer.Stream(server.Setup[..100_000], stallWhenDone: true);

        UpdateDownload result = await Downloader(stall: Short).DownloadAsync(server.Release(), Folder, new RecordingProgress(),
            TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
        Assert.Empty(FilesLeft());
    }

    [Fact]
    public async Task ASlowBody_IsNotAStall()
    {
        // The limit counts from the last byte, not from the start, so a download that keeps arriving can take longer than the limit: fifteen reads
        // of 160 ms are 2.4 s against a limit of 2 s. The gap between the two is wide because a busy build machine can hold one read up for
        // hundreds of milliseconds.
        server.Routes[FakeReleaseServer.InstallerAsset] = () => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new ChunkedStream(server.Setup, 20_000, delayPerRead: TimeSpan.FromMilliseconds(160))),
        };

        UpdateDownload result = await Downloader(stall: TimeSpan.FromSeconds(2)).DownloadAsync(server.Release(), Folder,
            new RecordingProgress(), TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.Ready, result.Outcome);
    }

    [Fact]
    public async Task AServerThatNeverAnswers_IsAFailedDownloadAfterTheHeaderLimit()
    {
        var silent = new FakeGitHubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var downloader = new UpdateDownloader(() => silent, disposeHandler: false, "1.0.1", Short, UpdateDownloader.StallTimeout,
            UpdateDownloader.MaximumInstallerBytes);

        UpdateDownload result = await downloader.DownloadAsync(server.Release(), Folder, new RecordingProgress(),
            TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
    }

    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(InvalidOperationException))]
    public async Task WhateverTheConnectionThrows_IsAFailedDownloadAndNeverAnException(Type exceptionType)
    {
        var broken = new FakeGitHubHandler((_, _) => throw (Exception)Activator.CreateInstance(exceptionType)!);
        var downloader = new UpdateDownloader(() => broken, disposeHandler: false, "1.0.1", UpdateDownloader.HeaderTimeout,
            UpdateDownloader.StallTimeout, UpdateDownloader.MaximumInstallerBytes);

        UpdateDownload result = await downloader.DownloadAsync(server.Release(), Folder, new RecordingProgress(),
            TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, result.Outcome);
    }

    [Fact]
    public async Task AFolderThatCannotBeMade_IsADiskFailure()
    {
        Directory.CreateDirectory(root);
        string blocker = Path.Combine(root, "a-file");
        await File.WriteAllTextAsync(blocker, "not a folder", TestContext.Current.CancellationToken);

        UpdateDownload result = await Downloader().DownloadAsync(server.Release(), Path.Combine(blocker, "inside"), new RecordingProgress(),
            TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.DiskFailed, result.Outcome);
        Assert.Empty(server.Handler.Requests);
    }

    [Fact]
    public async Task APartialFileThatCannotBeWritten_IsADiskFailure()
    {
        Directory.CreateDirectory(Path.Combine(Folder, FakeReleaseServer.InstallerName + ".partial"));

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.DiskFailed, result.Outcome);
    }

    [Fact]
    public async Task AnEarlierPartialFileAndAnEarlierSetup_AreReplaced()
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllTextAsync(Path.Combine(Folder, FakeReleaseServer.InstallerName + ".partial"), "left by a stopped download",
            TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(Folder, FakeReleaseServer.InstallerName), "an older copy", TestContext.Current.CancellationToken);

        UpdateDownload result = await Download(cancellation: TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.Ready, result.Outcome);
        Assert.Equal(server.Setup, await File.ReadAllBytesAsync(result.InstallerPath!, TestContext.Current.CancellationToken));
        Assert.Equal([FakeReleaseServer.InstallerName], FilesLeft());
    }

    private sealed class RecordingProgress : IProgress<DownloadProgress>
    {
        public List<DownloadProgress> Reports { get; } = [];

        public Action<DownloadProgress>? OnReport { get; init; }

        public void Report(DownloadProgress value)
        {
            Reports.Add(value);
            OnReport?.Invoke(value);
        }
    }
}
