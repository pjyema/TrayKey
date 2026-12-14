// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Core.Updates;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Updating;

/// <summary>The sentences of the update window that depend on what it was told: sizes in megabytes, the line for each way an update can fail, and
/// which of those a second try could mend. Pure, so they are the same for the window and for the tests, and read from the resources when asked,
/// never kept, so they follow the language.</summary>
internal static class UpdateWords
{
    private const double BytesPerMegabyte = 1_000_000d;

    /// <summary>A size as a whole number of megabytes, at least one: "about 53 MB" for a setup program of 52,788,881 bytes. Megabytes are
    /// millions of bytes, as GitHub shows a release asset's size.</summary>
    public static string WholeMegabytes(long bytes) =>
        Math.Max(1, (long)Math.Round(Math.Max(0, bytes) / BytesPerMegabyte, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

    /// <summary>A size in megabytes with one decimal, for a figure that moves: "12.3". The part that has come is rounded down, so it never reads
    /// as more than has come; the whole is rounded to the nearest tenth, so it agrees with <see cref="WholeMegabytes"/>.</summary>
    public static string TenthsOfMegabytes(long bytes, bool roundDown)
    {
        double tenths = Math.Max(0, bytes) / BytesPerMegabyte * 10;
        double whole = roundDown ? Math.Floor(tenths) : Math.Round(tenths, MidpointRounding.AwayFromZero);
        return (whole / 10).ToString("0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>The line under the progress bar: how much of the download has come.</summary>
    public static string Downloading(DownloadProgress progress) =>
        Words.Format(Strings.Update_Downloading, TenthsOfMegabytes(progress.ReceivedBytes, roundDown: true),
            TenthsOfMegabytes(progress.TotalBytes, roundDown: false));

    /// <summary>What the window says of a failed update, in the colour of a problem.</summary>
    public static string Failure(UpdateFailure failure) => failure switch
    {
        UpdateFailure.DownloadStopped => Strings.Update_FailedNetwork,
        UpdateFailure.ChecksumFailed => Strings.Update_FailedChecksum,
        UpdateFailure.NotInstalledCopy => Strings.Update_NotInstalledCopy,
        _ => Strings.Update_FailedStart,
    };

    /// <summary>Whether trying again could end differently: only a download that stopped. A file that did not match its checksum would be
    /// fetched the same way, and a copy Setup did not put here has nothing to run.</summary>
    public static bool CanTryAgain(UpdateFailure failure) => failure == UpdateFailure.DownloadStopped;
}
