// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>Passes a download's progress on to the prompt only when the whole percent changes: a setup program of 50 MB arrives in thousands
/// of reads, and a window that repainted for each would be the busiest thing in the app. A report is handed to <c>post</c> (the UI thread), in
/// the order it was made, and one that arrives after <see cref="Stop"/> is dropped, so the bar never moves back after the download ended.</summary>
internal sealed class PercentProgress : IProgress<DownloadProgress>
{
    private readonly Action<DownloadProgress> show;
    private readonly Action<Action> post;
    private int lastPercent;
    private volatile bool stopped;

    public PercentProgress(Action<DownloadProgress> show, Action<Action> post)
    {
        this.show = show;
        this.post = post;
    }

    public void Report(DownloadProgress value)
    {
        int percent = value.TotalBytes > 0 ? (int)Math.Clamp(value.ReceivedBytes * 100 / value.TotalBytes, 0, 100) : 0;
        if (Interlocked.Exchange(ref lastPercent, percent) == percent)
        {
            return;
        }

        post(() =>
        {
            if (!stopped)
            {
                show(value);
            }
        });
    }

    /// <summary>Ignores what is still to be shown: call it when the download has ended.</summary>
    public void Stop() => stopped = true;
}
