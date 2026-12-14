// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The checker that reads a folder of release files: what it offers, what it leaves alone, and that it never throws.</summary>
public sealed class LocalUpdateCheckerTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-local-check-");

    public void Dispose() => directory.Delete(recursive: true);

    private string Put(string name, string content = "setup")
    {
        string path = Path.Combine(directory.FullName, name);
        File.WriteAllText(path, content);
        return path;
    }

    private Task<UpdateCheckResult> Check(string current, string? folder = null) =>
        new LocalUpdateChecker(folder ?? directory.FullName).CheckAsync(current, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ANewerSetupInTheFolder_IsOffered_ShapedLikeAReleaseOfGitHub()
    {
        Put("TrayKey-1.1.0-beta.2-setup.exe", "twelve bytes");
        Put("SHA256SUMS.txt", "sums");

        UpdateCheckResult result = await Check("1.1.0-beta.1");

        Assert.Equal(UpdateOutcome.NewerAvailable, result.Outcome);
        ReleaseInfo release = result.Release!;
        Assert.Equal("1.1.0-beta.2", release.Version);
        Assert.Equal("TrayKey-1.1.0-beta.2-setup.exe", release.Installer!.Name);
        Assert.Equal(12, release.Installer.Size);
        Assert.Equal("SHA256SUMS.txt", release.Checksums!.Name);
        Assert.True(ReleaseLinks.IsReleaseDownload(release.Installer.DownloadUrl));
        Assert.True(ReleaseLinks.IsReleasePage(release.PageUrl));
        Assert.Equal(string.Empty, release.Notes);
    }

    [Fact]
    public async Task OfSeveralSetups_TheNewestByVersionRules_IsTheOneOffered()
    {
        Put("TrayKey-1.1.0-beta.9-setup.exe");
        Put("TrayKey-1.1.0-beta.10-setup.exe");
        Put("TrayKey-1.0.1-setup.exe");

        UpdateCheckResult result = await Check("1.0.1");
        Assert.Equal("1.1.0-beta.10", result.Release!.Version);

        Put("TrayKey-1.1.0-setup.exe");
        result = await Check("1.0.1");
        Assert.Equal("1.1.0", result.Release!.Version);
    }

    [Theory]
    [InlineData("1.1.0-beta.2")]
    [InlineData("1.1.0")]
    [InlineData("2.0.0")]
    public async Task ASetupThatIsTheSameOrOlderThanTheRunningApp_IsUpToDate(string current)
    {
        Put("TrayKey-1.1.0-beta.2-setup.exe");

        UpdateCheckResult result = await Check(current);

        Assert.Equal(UpdateOutcome.UpToDate, result.Outcome);
        Assert.Null(result.Release);
    }

    [Fact]
    public async Task AFolderWithoutSums_StillOffersTheSetup_ButWithNoListOfHashes()
    {
        Put("TrayKey-1.1.0-beta.2-setup.exe");

        UpdateCheckResult result = await Check("1.1.0-beta.1");

        Assert.Equal(UpdateOutcome.NewerAvailable, result.Outcome);
        Assert.NotNull(result.Release!.Installer);
        Assert.Null(result.Release.Checksums);
    }

    [Theory]
    [InlineData("TrayKey-1.1.0-beta.2-setup.exe.partial")]
    [InlineData("TrayKey-01.1.0-setup.exe")]
    [InlineData("TrayKey-v1.1.0-setup.exe")]
    [InlineData("TrayKey-1.1-setup.exe")]
    [InlineData("TrayKey-1.1.0-win-x64.zip")]
    [InlineData("TrayKey-setup.exe")]
    [InlineData("Other-1.1.0-setup.exe")]
    public async Task AFileThatIsNotASetupNamedAsTheReleaseScriptNamesIt_IsNotOffered(string name)
    {
        Put(name);

        UpdateCheckResult result = await Check("1.0.0");

        Assert.Equal(UpdateOutcome.CouldNotCheck, result.Outcome);
    }

    [Fact]
    public async Task AMissingFolder_AnEmptyOne_AndAVersionThatIsNotOne_CouldNotBeChecked()
    {
        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check("1.0.0", Path.Combine(directory.FullName, "nowhere"))).Outcome);
        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check("1.0.0")).Outcome);

        Put("TrayKey-1.1.0-setup.exe");
        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check("not a version")).Outcome);
    }

    [Fact]
    public async Task ASubfolder_IsNotSearched()
    {
        Directory.CreateDirectory(Path.Combine(directory.FullName, "next"));
        File.WriteAllText(Path.Combine(directory.FullName, "next", "TrayKey-1.1.0-setup.exe"), "setup");

        Assert.Equal(UpdateOutcome.CouldNotCheck, (await Check("1.0.0")).Outcome);
        Assert.Equal(UpdateOutcome.NewerAvailable, (await Check("1.0.0", Path.Combine(directory.FullName, "next"))).Outcome);
    }
}
