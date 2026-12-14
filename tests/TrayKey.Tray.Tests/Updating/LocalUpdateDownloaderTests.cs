// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Security.Cryptography;

namespace TrayKey.Tray.Tests;

/// <summary>The downloader that copies out of a folder of release files: it hands over a setup only when it is what the folder's sums list, and
/// leaves nothing half-written behind otherwise.</summary>
public sealed class LocalUpdateDownloaderTests : IDisposable
{
    private const string Version = "1.1.0-beta.2";

    private const string SetupName = "TrayKey-" + Version + "-setup.exe";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-local-download-");

    private string Source => Path.Combine(directory.FullName, "next");

    private string Destination => Path.Combine(directory.FullName, "updates", Version);

    public LocalUpdateDownloaderTests() => Directory.CreateDirectory(Source);

    public void Dispose() => directory.Delete(recursive: true);

    private static byte[] Bytes(int length)
    {
        var bytes = new byte[length];
        new Random(7).NextBytes(bytes);
        return bytes;
    }

    private static string HashOf(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>A setup of <paramref name="length"/> bytes and its sums, the way the release script writes them.</summary>
    private byte[] Arrange(int length = 300_000, string? sums = null)
    {
        byte[] setup = Bytes(length);
        File.WriteAllBytes(Path.Combine(Source, SetupName), setup);
        File.WriteAllText(Path.Combine(Source, "SHA256SUMS.txt"), sums ?? $"{HashOf(setup)}  {SetupName}\n");
        return setup;
    }

    private async Task<UpdateCheckResult> Offered(string current = "1.1.0-beta.1") =>
        await new LocalUpdateChecker(Source).CheckAsync(current, TestContext.Current.CancellationToken);

    private LocalUpdateDownloader Downloader() => new(Source, TimeSpan.Zero);

    private async Task<UpdateDownload> Download(List<DownloadProgress>? reports = null)
    {
        ReleaseInfo release = (await Offered()).Release!;
        return await Downloader().DownloadAsync(release, Destination, new Progress(reports ?? []), TestContext.Current.CancellationToken);
    }

    private bool NothingIsLeft() => !Directory.Exists(Destination) || Directory.GetFileSystemEntries(Destination).Length == 0;

    [Fact]
    public async Task ASetupThatMatchesItsSums_IsCopiedChecked_AndReported()
    {
        byte[] setup = Arrange();
        List<DownloadProgress> reports = [];

        UpdateDownload download = await Download(reports);

        Assert.Equal(DownloadOutcome.Ready, download.Outcome);
        Assert.Equal(Path.Combine(Destination, SetupName), download.InstallerPath);
        Assert.Equal(HashOf(setup), download.Sha256);
        Assert.Equal(Version, download.Version);
        Assert.Equal(setup, await File.ReadAllBytesAsync(download.InstallerPath!, TestContext.Current.CancellationToken));
        Assert.Equal([SetupName], Directory.GetFiles(Destination).Select(Path.GetFileName));
        Assert.Equal(new DownloadProgress(0, setup.Length), reports[0]);
        Assert.Equal(new DownloadProgress(setup.Length, setup.Length), reports[^1]);
        Assert.Equal(reports.OrderBy(report => report.ReceivedBytes), reports);
    }

    [Fact]
    public async Task AFolderWithoutSums_IsRefused_AndNothingIsCopied()
    {
        Arrange();
        File.Delete(Path.Combine(Source, "SHA256SUMS.txt"));

        UpdateDownload download = await Download();

        Assert.Equal(DownloadOutcome.ChecksumMissing, download.Outcome);
        Assert.Null(download.InstallerPath);
        Assert.True(NothingIsLeft());
    }

    [Theory]
    [InlineData("")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000  TrayKey-1.0.0-setup.exe\n")]
    public async Task SumsThatDoNotListTheSetup_AreRefused(string sums)
    {
        Arrange(sums: sums);

        UpdateDownload download = await Download();

        Assert.Equal(DownloadOutcome.ChecksumMissing, download.Outcome);
        Assert.True(NothingIsLeft());
    }

    [Fact]
    public async Task ASumsFileWithAWrongHash_IsRefused_AndNothingIsLeft()
    {
        Arrange(sums: $"{new string('a', 64)}  {SetupName}\n");

        UpdateDownload download = await Download();

        Assert.Equal(DownloadOutcome.ChecksumMismatch, download.Outcome);
        Assert.Null(download.InstallerPath);
        Assert.True(NothingIsLeft());
    }

    [Fact]
    public async Task ASetupChangedAfterTheSumsWereWritten_IsRefused_ThoughItIsTheSameLength()
    {
        byte[] setup = Arrange();
        ReleaseInfo release = (await Offered()).Release!;
        setup[1234] ^= 0xFF;
        await File.WriteAllBytesAsync(Path.Combine(Source, SetupName), setup, TestContext.Current.CancellationToken);

        UpdateDownload download = await Downloader().DownloadAsync(release, Destination, new Progress([]), TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.ChecksumMismatch, download.Outcome);
        Assert.True(NothingIsLeft());
    }

    [Fact]
    public async Task ASetupOfAnotherLengthThanTheReleaseSays_StoppedTheDownload()
    {
        byte[] setup = Arrange();
        ReleaseInfo release = (await Offered()).Release!;
        await File.WriteAllBytesAsync(Path.Combine(Source, SetupName), setup[..^1], TestContext.Current.CancellationToken);

        UpdateDownload download = await Downloader().DownloadAsync(release, Destination, new Progress([]), TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, download.Outcome);
        Assert.True(NothingIsLeft());
    }

    [Fact]
    public async Task ASetupThatIsGoneFromTheFolder_StoppedTheDownload()
    {
        Arrange();
        ReleaseInfo release = (await Offered()).Release!;
        File.Delete(Path.Combine(Source, SetupName));

        UpdateDownload download = await Downloader().DownloadAsync(release, Destination, new Progress([]), TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.NetworkFailed, download.Outcome);
        Assert.True(NothingIsLeft());
    }

    [Fact]
    public async Task ACancelPartWay_LeavesNothingBehind()
    {
        Arrange(length: 2_000_000);
        using var cancel = new CancellationTokenSource();
        ReleaseInfo release = (await Offered()).Release!;
        var seen = new List<DownloadProgress>();
        IProgress<DownloadProgress> stopAtHalf = new Progress(seen, report =>
        {
            if (report.ReceivedBytes >= report.TotalBytes / 2)
            {
                cancel.Cancel();
            }
        });

        UpdateDownload download = await Downloader().DownloadAsync(release, Destination, stopAtHalf, cancel.Token);

        Assert.Equal(DownloadOutcome.Cancelled, download.Outcome);
        Assert.True(seen.Count > 1);
        Assert.True(NothingIsLeft());
    }

    [Fact]
    public async Task AReleaseNamingAnotherFile_OrWithoutASetup_HasNoInstaller()
    {
        Arrange();
        ReleaseInfo release = (await Offered()).Release!;

        UpdateDownload other = await Downloader().DownloadAsync(
            release with { Installer = release.Installer! with { Name = @"..\TrayKey-evil-setup.exe" } }, Destination, new Progress([]),
            TestContext.Current.CancellationToken);
        UpdateDownload none = await Downloader().DownloadAsync(release with { Installer = null }, Destination, new Progress([]),
            TestContext.Current.CancellationToken);
        UpdateDownload another = await Downloader().DownloadAsync(release with { Version = "1.1.0-beta.3" }, Destination, new Progress([]),
            TestContext.Current.CancellationToken);

        Assert.All([other, none, another], download => Assert.Equal(DownloadOutcome.NoInstaller, download.Outcome));
        Assert.True(NothingIsLeft());
    }

    [Fact]
    public async Task ADestinationThatCannotBeMade_IsADiskFailure()
    {
        Arrange();
        string blocked = Path.Combine(directory.FullName, "blocker");
        await File.WriteAllTextAsync(blocked, "a file where a folder is wanted", TestContext.Current.CancellationToken);
        ReleaseInfo release = (await Offered()).Release!;

        UpdateDownload download = await Downloader().DownloadAsync(
            release, Path.Combine(blocked, "inside"), new Progress([]), TestContext.Current.CancellationToken);

        Assert.Equal(DownloadOutcome.DiskFailed, download.Outcome);
    }

    [Fact]
    public async Task ANullReleaseOrProgress_IsAMistakeOfTheCaller_NotAnOutcome()
    {
        ReleaseInfo release = new("1.1.0", new Uri("https://github.com/pjyema/TrayKey/releases/tag/v1.1.0"), string.Empty, null, null);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Downloader().DownloadAsync(null!, Destination, new Progress([]), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Downloader().DownloadAsync(release, Destination, null!, TestContext.Current.CancellationToken));
    }

    /// <summary>Records each report as it is made, on the caller's thread, so a test can read them as soon as the download returns.</summary>
    private sealed class Progress(List<DownloadProgress> reports, Action<DownloadProgress>? each = null) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value)
        {
            reports.Add(value);
            each?.Invoke(value);
        }
    }
}
