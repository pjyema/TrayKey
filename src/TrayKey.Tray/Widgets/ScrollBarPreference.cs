// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using Windows.UI.ViewManagement;

namespace TrayKey.Tray.Widgets;

/// <summary>Whether Windows hides scroll bars until the pointer is near them (Settings > Accessibility > Visual effects > Always show
/// scrollbars turns that off). A person who asked to always see scroll bars gets the thin bar in its wide form all the time. Read from
/// <c>UISettings</c>; if Windows cannot say, the bar hides, as the system's own do by default. A test says what it is through
/// <see cref="Reader"/>.</summary>
internal static class ScrollBarPreference
{
    private static readonly Lock gate = new();
    private static UISettings? settings;

    /// <summary>What the current preference is: true when scroll bars hide. Replaced by a test.</summary>
    internal static Func<bool> Reader { get; set; } = ReadFromWindows;

    /// <summary>Whether scroll bars hide until the pointer is near.</summary>
    internal static bool AutoHides => Reader();

    /// <summary>Calls <paramref name="changed"/> (on a thread of Windows' choosing) whenever the preference changes, until the returned handle is
    /// disposed. Nothing is watched if Windows has no such setting.</summary>
    internal static IDisposable Watch(Action changed)
    {
        UISettings? source = Settings();
        if (source is null)
        {
            return new Subscription(() => { });
        }

        void OnChanged(UISettings sender, UISettingsAutoHideScrollBarsChangedEventArgs args) => changed();
        try
        {
            source.AutoHideScrollBarsChanged += OnChanged;
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException or NotImplementedException)
        {
            return new Subscription(() => { });
        }

        return new Subscription(() => source.AutoHideScrollBarsChanged -= OnChanged);
    }

    private static UISettings? Settings()
    {
        // One instance for the whole run: a second one, made by a thread that raced the first, would be a WinRT object left to the finalizer.
        lock (gate)
        {
            try
            {
                return settings ??= new UISettings();
            }
            catch (Exception exception) when (exception is COMException or InvalidOperationException or TypeLoadException)
            {
                return null;
            }
        }
    }

    private static bool ReadFromWindows()
    {
        try
        {
            return Settings()?.AutoHideScrollBars ?? true;
        }
        catch (Exception exception) when (exception is COMException or InvalidOperationException or MissingMethodException)
        {
            return true;
        }
    }

    /// <summary>Takes a handler off once, however often it is disposed, and tolerates Windows refusing: a bar that goes away must not throw
    /// from its handle's destruction over a setting.</summary>
    internal sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private Action? pending = unsubscribe;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref pending, null) is not { } remove)
            {
                return;
            }

            try
            {
                remove();
            }
            catch (Exception exception) when (exception is COMException or InvalidOperationException or NotImplementedException)
            {
                // Nothing is left to remove.
            }
        }
    }
}
