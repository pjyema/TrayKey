// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.Win32;

namespace TrayKey.Tray.App;

/// <summary>Explorer's per-icon settings in the current user's registry. Undocumented, so this only reads two values and writes one: it never
/// creates, renames or deletes an entry, and never works out an entry's name (Explorer's hash), it finds it by its values.</summary>
internal sealed class NotifyIconStore : INotifyIconStore
{
    private const string KeyPath = @"Control Panel\NotifyIconSettings";

    public bool Exists
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key is not null;
        }
    }

    public IReadOnlyList<NotifyIconEntry> Entries()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key is null)
        {
            return [];
        }

        List<NotifyIconEntry> entries = [];
        foreach (string id in key.GetSubKeyNames())
        {
            using RegistryKey? entry = key.OpenSubKey(id);
            if (entry?.GetValue("ExecutablePath") is string path)
            {
                entries.Add(new NotifyIconEntry(id, path, entry.GetValue("IsPromoted") as int?));
            }
        }

        return entries;
    }

    public void Promote(string id)
    {
        using RegistryKey? entry = Registry.CurrentUser.OpenSubKey($@"{KeyPath}\{id}", writable: true);
        entry?.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
    }
}
