// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class UpdateDownloadTests
{
    [Fact]
    public void AReadyDownload_CarriesItsFileHashAndVersion()
    {
        UpdateDownload download = UpdateDownload.Ready(@"C:\updates\1.5.0\setup.exe", new string('a', 64), "1.5.0");

        Assert.Equal(DownloadOutcome.Ready, download.Outcome);
        Assert.Equal(@"C:\updates\1.5.0\setup.exe", download.InstallerPath);
        Assert.Equal(new string('a', 64), download.Sha256);
        Assert.Equal("1.5.0", download.Version);
    }

    [Theory]
    [InlineData(DownloadOutcome.Cancelled)]
    [InlineData(DownloadOutcome.NoInstaller)]
    [InlineData(DownloadOutcome.NetworkFailed)]
    [InlineData(DownloadOutcome.ChecksumMissing)]
    [InlineData(DownloadOutcome.ChecksumMismatch)]
    [InlineData(DownloadOutcome.DiskFailed)]
    public void AFailedDownload_HasNoFile(DownloadOutcome outcome)
    {
        UpdateDownload download = UpdateDownload.Failed(outcome);

        Assert.Equal(outcome, download.Outcome);
        Assert.Null(download.InstallerPath);
        Assert.Null(download.Sha256);
        Assert.Null(download.Version);
    }

    [Fact]
    public void ReadyCannotBeMadeWithoutAFile()
    {
        Assert.Throws<ArgumentException>(() => UpdateDownload.Failed(DownloadOutcome.Ready));
        Assert.Throws<ArgumentException>(() => UpdateDownload.Ready(string.Empty, new string('a', 64), "1.5.0"));
        Assert.Throws<ArgumentException>(() => UpdateDownload.Ready(@"C:\x.exe", string.Empty, "1.5.0"));
    }
}
