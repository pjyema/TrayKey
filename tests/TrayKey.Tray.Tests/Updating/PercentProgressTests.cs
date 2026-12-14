// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>A download's progress reaches the prompt once for each whole percent, in order, and not at all after the download has ended.</summary>
public sealed class PercentProgressTests
{
    private static readonly Action<Action> Inline = action => action();

    [Fact]
    public void ThousandsOfReads_ReachThePrompt_AtMostOncePerPercent_AndInOrder()
    {
        var shown = new List<DownloadProgress>();
        var progress = new PercentProgress(shown.Add, Inline);

        for (long received = 1; received <= 100_000; received++)
        {
            progress.Report(new DownloadProgress(received, 100_000));
        }

        Assert.Equal(100, shown.Count);
        Assert.Equal(Enumerable.Range(1, 100).Select(percent => percent * 1000L), shown.Select(item => item.ReceivedBytes));
    }

    [Fact]
    public void ZeroPercent_IsNotReported_BecauseTheStartWasAlreadyShown()
    {
        var shown = new List<DownloadProgress>();
        var progress = new PercentProgress(shown.Add, Inline);

        progress.Report(new DownloadProgress(10, 100_000));

        Assert.Empty(shown);
    }

    [Fact]
    public void ASizeThatIsNotKnown_ShowsNothing_AndDoesNotDivideByZero()
    {
        var shown = new List<DownloadProgress>();
        var progress = new PercentProgress(shown.Add, Inline);

        progress.Report(new DownloadProgress(5_000, 0));

        Assert.Empty(shown);
    }

    [Fact]
    public void AReportMadeBeforeStopButShownAfterIt_IsDropped()
    {
        var shown = new List<DownloadProgress>();
        var queued = new List<Action>();
        var progress = new PercentProgress(shown.Add, queued.Add);

        progress.Report(new DownloadProgress(50, 100));
        progress.Stop();
        foreach (Action action in queued)
        {
            action();
        }

        Assert.Empty(shown);
    }
}
