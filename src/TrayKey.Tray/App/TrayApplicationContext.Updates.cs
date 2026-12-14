// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Preferences;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Updating;

namespace TrayKey.Tray.App;

/// <summary>The optional update check: everything here exists only when <c>TrayKey.Updates.dll</c> was found beside the app. Without it
/// <see cref="updateChecker"/> is <c>null</c>, no controller is made and no timer is ever armed. Installing an update needs the component's
/// downloader and a prompt to ask the person in; without either the app announces a newer version and opens its page.</summary>
internal sealed partial class TrayApplicationContext
{
    /// <summary>A sentence is read in longer than the word a toast usually holds.</summary>
    private const int UpdateToastMilliseconds = 6000;

    private readonly IUpdateChecker? updateChecker;
    private IUpdateDownloader? updateDownloader;
    private UpdateController? updates;

    private IUpdateChecker? LoadUpdateChecker()
    {
        IUpdateChecker? checker = UpdateComponent.TryLoad(AppContext.BaseDirectory, message => log.Record("updates", message));
        if (checker is not null)
        {
            log.Record("updates", "the update component is installed");
            updateDownloader = UpdateComponent.TryLoadDownloader(
                AppContext.BaseDirectory, AppVersion.Display, message => log.Record("updates", message));
        }

        return checker;
    }

    /// <summary>The menu's actions with the two update items, when the component is installed; without it they stay <c>null</c> and the menu has
    /// neither.</summary>
    private TrayMenuActions WithUpdateItems(TrayMenuActions actions) => updateChecker is null
        ? actions
        : actions with { CheckForUpdates = () => _ = CheckForUpdatesAsync(), OpenReleasePage = OpenAvailableUpdate };

    /// <summary>The automatic look follows the setting: armed when it is turned on, cancelled when it is turned off.</summary>
    private void RescheduleUpdates(TraySettings before)
    {
        if (settings.CheckForUpdates != before.CheckForUpdates)
        {
            updates?.Reschedule();
        }
    }

    private void StartUpdateChecks()
    {
        if (updateChecker is null)
        {
            return;
        }

        updates = new UpdateController(
            updateChecker, AppVersion.Display, () => settings, ApplySettings, () => DateTimeOffset.UtcNow, new FormsOneShotTimer(),
            message => log.Record("updates", message), MakeInstallation());
        updates.QuitRequested += (_, _) => _ = QuitAsync();
        updates.ReleasePageRequested += (_, release) => OpenReleasePage(release);
        // Posted, so that the words are made in the language the app speaks when they show (a check outlives a change of language).
        updates.Told += (_, result) => OnUiThread(() => AnnounceUpdate(result));
        updates.AvailableChanged += (_, release) => OnUiThread(() => menu.ShowAvailableUpdate(release?.Version));
        updates.Reschedule();
        updates.ReportPendingUpdate();
    }

    /// <summary>What installing an update takes, or <c>null</c> when something is missing: the component's downloader, and a prompt to show it
    /// in.</summary>
    private UpdateInstallation? MakeInstallation()
    {
        if (updateDownloader is null || MakeUpdatePrompt() is not { } prompt)
        {
            return null;
        }

        string appFolder = AppContext.BaseDirectory;
        return new UpdateInstallation(
            updateDownloader, prompt, new UpdateHandOff(UpdateHandOff.StartProcess, message => log.Record("updates", message)),
            UpdateFolder.Root(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)), appFolder, OnUiThread,
            CanInstall: Uninstaller.Find(appFolder) is not null);
    }

    /// <summary>The prompt the person is asked in. The app has no window for it, so there is none: the controller then announces a newer
    /// version and the menu opens its release page.</summary>
    private static IUpdatePrompt? MakeUpdatePrompt() => null;

    private async Task CheckForUpdatesAsync()
    {
        if (updates is null)
        {
            return;
        }

        // Greyed while it runs: a check can take up to ten seconds, and a second click has nothing to add.
        ToolStripMenuItem? item = menu.CheckForUpdates;
        item?.Enabled = false;
        try
        {
            await updates.CheckNowAsync();
        }
        finally
        {
            item?.Enabled = true;
        }
    }

    private void AnnounceUpdate(UpdateCheckResult result) =>
        Announce(
            result.Outcome switch
            {
                UpdateOutcome.NewerAvailable => Words.Format(Strings.Toast_UpdateAvailable, result.Release!.Version),
                UpdateOutcome.UpToDate => Words.Format(Strings.Toast_UpToDate, AppVersion.Display),
                _ => Strings.Toast_UpdateCheckFailed,
            },
            UpdateToastMilliseconds);

    /// <summary>The menu's item for a newer version: the prompt when there is one, else the version's page.</summary>
    private void OpenAvailableUpdate()
    {
        if (updates is { } controller && !controller.OfferAvailable() && controller.Available is { } release)
        {
            OpenReleasePage(release);
        }
    }

    /// <summary>Opens the page of a newer version. The address was built by the checker from the release's tag and is checked again by the shell
    /// launcher: only a release page of this project opens.</summary>
    private void OpenReleasePage(ReleaseInfo release)
    {
        if (!ShellLauncher.TryOpenReleasePage(release.PageUrl))
        {
            log.Record("updates", "the release page could not be opened");
        }
    }
}
