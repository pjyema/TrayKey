// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>An update prompt that only writes down what it was told, and says what the person "chose" when a test tells it to.</summary>
internal sealed class FakeUpdatePrompt : IUpdatePrompt
{
    public event EventHandler<UpdateChoice>? Chosen;

    /// <summary>Everything the controller said, in order, as short words: <c>offer 1.5.0 install</c>, <c>downloading 50</c>,
    /// <c>failed ChecksumFailed</c>.</summary>
    public List<string> Calls { get; } = [];

    public int Subscribers => Chosen?.GetInvocationList().Length ?? 0;

    public void Choose(UpdateChoice choice) => Chosen?.Invoke(this, choice);

    public void Offer(ReleaseInfo release, bool canInstall) => Calls.Add($"offer {release.Version} {(canInstall ? "install" : "page-only")}");

    public void Downloading(DownloadProgress progress) =>
        Calls.Add($"downloading {(progress.TotalBytes == 0 ? 0 : progress.ReceivedBytes * 100 / progress.TotalBytes)}");

    public void Verifying() => Calls.Add("verifying");

    public void Closing() => Calls.Add("closing");

    public void Failed(UpdateFailure failure, ReleaseInfo release) => Calls.Add($"failed {failure}");

    public void Updated(string version) => Calls.Add($"updated {version}");

    public void DidNotInstall(string version) => Calls.Add($"did-not-install {version}");
}
