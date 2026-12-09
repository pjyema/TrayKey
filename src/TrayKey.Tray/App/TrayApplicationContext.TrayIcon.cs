// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Localization;
using TrayKey.Tray.Updating;

namespace TrayKey.Tray.App;

internal sealed partial class TrayApplicationContext
{
    /// <summary>Carries out setup's one-time request to show the icon by the clock, if there is one. Called once the icon is up: Explorer has an
    /// entry for it only after that.</summary>
    private TrayIconPromoter StartIconPromotion()
    {
        string request = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DisplayText.AppName, TrayIconPromotion.RequestFileName);
        TrayIconPromoter promoter = new(new NotifyIconStore(), request, Environment.ProcessPath ?? string.Empty, new FormsOneShotTimer(), log);
        promoter.Start();
        return promoter;
    }
}
