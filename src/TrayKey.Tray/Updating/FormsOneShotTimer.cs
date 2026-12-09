// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Timer = System.Windows.Forms.Timer;

namespace TrayKey.Tray.Updating;

/// <summary>A WinForms timer that stops itself the moment it fires, so between two looks for a new version (a day apart) nothing ticks. Its
/// interval is held to what a timer can count (about 24 days), far more than the schedule asks.</summary>
internal sealed class FormsOneShotTimer : IOneShotTimer
{
    private readonly Timer timer = new();
    private Action? elapsed;

    public FormsOneShotTimer() => timer.Tick += (_, _) =>
    {
        timer.Stop();
        Action? due = elapsed;
        elapsed = null;
        due?.Invoke();
    };

    public void Arm(TimeSpan delay, Action elapsed)
    {
        timer.Stop();
        this.elapsed = elapsed;
        timer.Interval = (int)Math.Clamp(delay.TotalMilliseconds, 1, int.MaxValue);
        timer.Start();
    }

    public void Cancel()
    {
        timer.Stop();
        elapsed = null;
    }

    public void Dispose() => timer.Dispose();
}
