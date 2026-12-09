// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>What makes the <see cref="FrameClock"/> tick while it runs. UI thread only, except for what a source does on its own thread.</summary>
internal interface IFrameSource : IDisposable
{
    string Name { get; }

    bool IsRunning { get; }

    /// <summary>Ticks the source has dropped because the one before had not been stepped yet (the UI thread was busy).</summary>
    long CoalescedTicks { get; }

    /// <summary>Whether a thread of the source's own exists: it does only while the source runs.</summary>
    bool HasThread { get; }

    /// <summary>Whether the display's high refresh rate is being asked for.</summary>
    bool Boosted { get; }

    void Start();

    void Stop();
}
