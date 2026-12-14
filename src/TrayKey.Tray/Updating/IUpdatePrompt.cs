// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>What the update controller says to the person, and the answers it hears back. The window implements it; a test gives a fake that
/// records the calls. Every method is called on the UI thread, and none may block.</summary>
internal interface IUpdatePrompt
{
    /// <summary>The person chose something in the prompt, or closed it (<see cref="UpdateChoice.Cancel"/> while a download runs,
    /// <see cref="UpdateChoice.Later"/> otherwise).</summary>
    event EventHandler<UpdateChoice>? Chosen;

    /// <summary>Shows <paramref name="release"/> and what installing it will do. With <paramref name="canInstall"/> false there is no way to
    /// install it from here and the prompt offers only the release page.</summary>
    void Offer(ReleaseInfo release, bool canInstall);

    /// <summary>The download has started or has come further.</summary>
    void Downloading(DownloadProgress progress);

    /// <summary>The download is complete and is being checked once more before it is started.</summary>
    void Verifying();

    /// <summary>Setup has been started and the app is about to close for it.</summary>
    void Closing();

    /// <summary>The update did not go ahead for <paramref name="failure"/>; the prompt says so where it is, with a way forward.</summary>
    void Failed(UpdateFailure failure, ReleaseInfo release);

    /// <summary>The app has started as the version an update was started for, which is told once.</summary>
    void Updated(string version);

    /// <summary>The app has started as another version than the one an update was started for: Setup did not finish.</summary>
    void DidNotInstall(string version);
}
