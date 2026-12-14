// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Updates;

namespace TrayKey.Tests;

/// <summary>The one test that reaches GitHub, so it is skipped unless it is asked for by name: <c>--explicit only</c> on the test run. It is
/// never part of the gate, which must pass offline. It shows that what the fakes pretend is what GitHub does (the redirect, the asset host, the
/// sums, the digest) and runs nothing it downloads.</summary>
public class UpdateDownloaderLiveTests
{
    [Fact(Explicit = true)]
    public async Task TheLatestReleasesRealSetup_IsDownloadedAndChecked()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string folder = Path.Combine(Path.GetTempPath(), "TrayKeyLiveTest-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Version 0.0.1 makes whatever is the latest release "newer", so this is the real reply, digest and all.
            UpdateCheckResult found = await new UpdateChecker().CheckAsync("0.0.1", cancel);
            Assert.Equal(UpdateOutcome.NewerAvailable, found.Outcome);
            ReleaseInfo release = found.Release!;
            Assert.NotNull(release.Installer);

            UpdateDownload result = await new UpdateDownloader("0.0.1").DownloadAsync(release, folder, new Progress<DownloadProgress>(), cancel);

            Assert.Equal(DownloadOutcome.Ready, result.Outcome);
            Assert.Equal(release.Installer.Size, new FileInfo(result.InstallerPath!).Length);
            if (release.Installer.Sha256 is { } published)
            {
                Assert.Equal(published, result.Sha256);
            }

            Assert.Equal([release.Installer.Name], Directory.GetFiles(folder).Select(Path.GetFileName));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
