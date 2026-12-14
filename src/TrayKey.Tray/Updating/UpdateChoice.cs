// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Updating;

/// <summary>What the person chose in the update prompt.</summary>
internal enum UpdateChoice
{
    /// <summary>Download the update and install it (also what <i>Try again</i> asks for).</summary>
    Install,

    /// <summary>Do not offer this version again by itself.</summary>
    Skip,

    /// <summary>Close the prompt and decide another time; nothing is remembered.</summary>
    Later,

    /// <summary>Stop the download in progress, and close the prompt too if it is closed while downloading.</summary>
    Cancel,

    /// <summary>Open the version's page on GitHub.</summary>
    OpenReleasePage,
}
