// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Security;
using TrayKey.Tray.Updating;

namespace TrayKey.Tray.App;

/// <summary>Carries out setup's request to show the tray icon by the clock (<see cref="TrayIconPromotion"/>), once, after the icon is up.
/// Explorer writes the icon's entry a moment after it first appears, so the app looks again on a one-shot timer a few times and then stops; a
/// request still unmet waits for the next start. With no request nothing runs, so idle stays idle. The log names no path.</summary>
internal sealed class TrayIconPromoter(
    INotifyIconStore store, string requestFile, string exePath, IOneShotTimer timer, IDiagnosticLog log,
    Func<Environment.SpecialFolder, string>? folderOf = null) : IDisposable
{
    private const string Category = "tray icon";

    // Between one look and the next: about 2, 5, 15, 30 and 60 seconds after the icon was shown.
    private static readonly TimeSpan[] Pauses =
        [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    private readonly Func<Environment.SpecialFolder, string> folderOf = folderOf ?? Environment.GetFolderPath;
    private int looks;

    /// <summary>Looks once now, and arms the next look if Explorer has no entry yet. Call it once the icon is shown.</summary>
    public void Start()
    {
        if (File.Exists(requestFile))
        {
            Look();
        }
    }

    public void Dispose() => timer.Dispose();

    private void Look()
    {
        try
        {
            string? requested = ReadRequest();
            bool exists = store.Exists;
            IReadOnlyList<NotifyIconEntry> entries = exists ? store.Entries() : [];
            switch (TrayIconPromotion.Next(requested, exePath, exists, entries, folderOf))
            {
                case PromotionStep.Unsupported:
                    File.Delete(requestFile);
                    log.Record(Category, "this Windows keeps no per-icon settings; setup's request to show the icon was dropped");
                    break;
                case PromotionStep.Promote:
                    foreach (NotifyIconEntry entry in TrayIconPromotion.Ours(entries, exePath, folderOf).Where(entry => entry.IsPromoted != 1))
                    {
                        store.Promote(entry.Id);
                    }

                    File.Delete(requestFile);
                    log.Record(Category, "shown on the taskbar by the clock, as asked in setup");
                    break;
                case PromotionStep.Wait when looks < Pauses.Length:
                    timer.Arm(Pauses[looks++], Look);
                    break;
                case PromotionStep.Wait:
                    log.Record(Category, "Windows has no entry for the icon yet; setup's request waits for the next start");
                    break;
                default:
                    break;
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or SecurityException)
        {
            log.Record(Category, $"could not show the icon by the clock ({problem.GetType().Name}); the request is kept");
        }
    }

    private string? ReadRequest()
    {
        try
        {
            return File.Exists(requestFile) ? File.ReadAllText(requestFile) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
