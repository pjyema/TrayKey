// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>The part of the update controller that acts on the person's answers: what is offered, skipped, downloaded and started, and what is
/// told of an update once the app has started again. Nothing here happens unless the person clicked, and nothing here has a window: it speaks
/// through <see cref="IUpdatePrompt"/>.</summary>
internal sealed partial class UpdateController
{
    private ReleaseInfo? offered;
    private CancellationTokenSource? downloading;
    private bool installing;

    /// <summary>Raised, on the UI thread, once Setup has started: the app must end now, since Setup waits for it to close.</summary>
    public event EventHandler? QuitRequested;

    /// <summary>Raised when the person asks for the page of the version on offer.</summary>
    public event EventHandler<ReleaseInfo>? ReleasePageRequested;

    /// <summary>Puts the newer version found in this run (the one the menu item stands for) to the person. Returns whether the prompt took it:
    /// <c>false</c> when there is nothing known or no prompt to show it in, so the caller falls back to the release page.</summary>
    public bool OfferAvailable() => Available is { } release && Offer(release);

    /// <summary>Tells the person how an update started in an earlier run came out, once, and clears what it left on disk. A run that started no
    /// update only clears. The file keeps Setup's own log when the update did not come up, because that is what the person has to read.</summary>
    public void ReportPendingUpdate()
    {
        if (installation is not { } parts)
        {
            return;
        }

        UpdateAftermath? aftermath = UpdateAftermath.Of(settings().PendingUpdateVersion, currentVersion);
        if (aftermath is not null)
        {
            change(current => current with { PendingUpdateVersion = null });
            log(aftermath.Installed
                ? $"update: now running version {aftermath.Version}, as the update was for"
                : $"update: the update to version {aftermath.Version} did not install; Setup's log is {UpdateFolder.LogPath(parts.UpdatesFolder)}");
        }

        UpdateFolder.Clear(parts.UpdatesFolder, keepSetupLog: aftermath is { Installed: false });
        if (aftermath is { Installed: true })
        {
            parts.Prompt.Updated(aftermath.Version);
        }
        else if (aftermath is not null)
        {
            parts.Prompt.DidNotInstall(aftermath.Version);
        }
    }

    /// <summary>Shows <paramref name="release"/> in the prompt. Returns <c>false</c> without a prompt (the caller announces instead); while an
    /// update is downloading it returns <c>true</c> and does nothing, since the prompt is already on it.</summary>
    private bool Offer(ReleaseInfo release)
    {
        if (installation is not { } parts)
        {
            return false;
        }

        if (!installing && !disposed)
        {
            offered = release;
            parts.Prompt.Offer(release, parts.CanInstall);
        }

        return true;
    }

    private void OnChosen(object? sender, UpdateChoice choice)
    {
        switch (choice)
        {
            case UpdateChoice.Install:
                _ = InstallAsync();
                break;
            case UpdateChoice.Cancel:
                downloading?.Cancel();
                break;
            case UpdateChoice.Skip:
                Skip();
                break;
            case UpdateChoice.OpenReleasePage when offered is { } release:
                ReleasePageRequested?.Invoke(this, release);
                break;
            case UpdateChoice.Later:
            default:
                break;
        }
    }

    private void Skip()
    {
        if (offered is not { } release || installing)
        {
            return;
        }

        change(current => current with { SkippedUpdateVersion = release.Version });
        log($"update: version {release.Version} skipped");
        if (Available?.Version == release.Version)
        {
            Know(null);
        }
    }

    /// <summary>Downloads the version on offer, checks it and starts Setup, telling the prompt each step. Every way it can end other than a
    /// started Setup leaves the prompt with a state to show and nothing on disk.</summary>
    internal async Task InstallAsync()
    {
        if (installation is not { } parts || offered is not { } release || installing || disposed)
        {
            return;
        }

        if (!parts.CanInstall)
        {
            parts.Prompt.Failed(UpdateFailure.NotInstalledCopy, release);
            return;
        }

        installing = true;
        using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
        downloading = source;
        try
        {
            await DownloadAndHandOffAsync(parts, release, source.Token);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log($"update: the update failed unexpectedly ({exception.GetType().Name})");
            UpdateFolder.Delete(UpdateFolder.For(parts.UpdatesFolder, release.Version));
            parts.Prompt.Failed(UpdateFailure.DownloadStopped, release);
        }
        finally
        {
            downloading = null;
            installing = false;
        }
    }

    private async Task DownloadAndHandOffAsync(UpdateInstallation parts, ReleaseInfo release, CancellationToken cancellationToken)
    {
        // The version becomes a folder name, so it must be one: a release's tag is checked by the checker, and this is the second look.
        if (!SemanticVersion.TryParse(release.Version, out _) || release.Installer is null)
        {
            log("update: the release has no setup program this app can fetch");
            parts.Prompt.Failed(UpdateFailure.SetupNotStarted, release);
            return;
        }

        string folder = UpdateFolder.For(parts.UpdatesFolder, release.Version);
        var progress = new PercentProgress(parts.Prompt.Downloading, parts.Post);
        parts.Prompt.Downloading(new DownloadProgress(0, release.Installer.Size));
        log($"update: downloading version {release.Version}");

        UpdateDownload download = await FetchAsync(parts, release, folder, progress, cancellationToken);
        progress.Stop();
        if (disposed)
        {
            return;
        }

        if (download.Outcome != DownloadOutcome.Ready)
        {
            UpdateFolder.Delete(folder);
            log($"update: the download ended: {download.Outcome}");
            Report(parts, release, download.Outcome);
            return;
        }

        parts.Prompt.Verifying();
        change(current => current with { PendingUpdateVersion = release.Version });
        UpdateHandOff.Outcome handOff = await Task.Run(
            () => parts.HandOff.Start(download, parts.AppFolder, parts.UpdatesFolder), CancellationToken.None);
        if (handOff == UpdateHandOff.Outcome.Started)
        {
            parts.Prompt.Closing();
            QuitRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        change(current => current with { PendingUpdateVersion = null });
        UpdateFolder.Delete(folder);
        parts.Prompt.Failed(
            handOff == UpdateHandOff.Outcome.ChecksumMismatch ? UpdateFailure.ChecksumFailed : UpdateFailure.SetupNotStarted, release);
    }

    /// <summary>One download, on the pool like the checker's look, never throwing: a downloader that does is a failed download.</summary>
    private async Task<UpdateDownload> FetchAsync(UpdateInstallation parts, ReleaseInfo release, string folder, PercentProgress progress,
        CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(() => parts.Downloader.DownloadAsync(release, folder, progress, cancellationToken), CancellationToken.None)
                ?? UpdateDownload.Failed(DownloadOutcome.NetworkFailed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log($"update: the downloader failed ({exception.GetType().Name})");
            return UpdateDownload.Failed(DownloadOutcome.NetworkFailed);
        }
    }

    private static void Report(UpdateInstallation parts, ReleaseInfo release, DownloadOutcome outcome)
    {
        switch (outcome)
        {
            case DownloadOutcome.Cancelled:
                parts.Prompt.Offer(release, parts.CanInstall);
                break;
            case DownloadOutcome.ChecksumMissing:
            case DownloadOutcome.ChecksumMismatch:
                parts.Prompt.Failed(UpdateFailure.ChecksumFailed, release);
                break;
            case DownloadOutcome.NoInstaller:
                parts.Prompt.Failed(UpdateFailure.SetupNotStarted, release);
                break;
            default:
                parts.Prompt.Failed(UpdateFailure.DownloadStopped, release);
                break;
        }
    }
}
