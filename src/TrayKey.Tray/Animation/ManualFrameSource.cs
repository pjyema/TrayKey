// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>A source that is a flag and nothing more: the frames come from <see cref="FrameClock.TickForTest"/>, which is how tests step the
/// clock by hand.</summary>
internal sealed class ManualFrameSource : IFrameSource
{
    public string Name => "manual";

    public bool IsRunning { get; private set; }

    public long CoalescedTicks => 0;

    public bool HasThread => false;

    public bool Boosted => false;

    public void Start() => IsRunning = true;

    public void Stop() => IsRunning = false;

    public void Dispose()
    {
        // nothing to release
    }
}
