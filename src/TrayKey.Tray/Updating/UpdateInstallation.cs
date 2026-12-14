// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>What the controller needs to install an update, and only exists when everything it takes is there: the downloader from the update
/// component, a prompt to talk to the person through, and a way to start Setup.</summary>
/// <param name="Downloader">Fetches and verifies the setup program.</param>
/// <param name="Prompt">Where the person sees the offer and answers it.</param>
/// <param name="HandOff">Starts the verified setup program.</param>
/// <param name="UpdatesFolder">The app's own folder for downloads, <c>%LOCALAPPDATA%\TrayKey\updates</c>.</param>
/// <param name="AppFolder">The folder this copy runs from, which Setup is told to update in place.</param>
/// <param name="Post">Runs an action on the UI thread, in the order given; a download's progress is reported from another thread.</param>
/// <param name="CanInstall">Whether Setup put this copy here (it left an uninstall program beside it); an unpacked ZIP cannot update itself.</param>
internal sealed record UpdateInstallation(
    IUpdateDownloader Downloader, IUpdatePrompt Prompt, UpdateHandOff HandOff, string UpdatesFolder, string AppFolder,
    Action<Action> Post, bool CanInstall);
