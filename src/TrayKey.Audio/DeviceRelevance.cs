// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>Which of Windows' notifications about devices are worth a restart of the capture. With no device chosen, the capture follows Windows'
/// default, so a new default is news and nothing else is. With a device chosen and plugged in, the capture stays on it whatever the default does
/// (moving would cut the music for nothing), and only that device going away is news. With a device chosen and unplugged, the default stands in
/// for it, so a new default is news again, and so is the chosen device coming back. Pure, so that it is tested without Windows; the notifications
/// arrive on audio threads of Windows' own, hence the lock.</summary>
internal sealed class DeviceRelevance(string? chosenId, bool chosenActive)
{
    private readonly Lock gate = new();
    private bool onChosen = chosenId is not null && chosenActive;

    /// <summary>Whether a change of Windows' default device matters: it does unless the capture is on the chosen device.</summary>
    public bool DefaultChanged()
    {
        lock (gate)
        {
            return !onChosen;
        }
    }

    /// <summary>Whether a change in the state of the device <paramref name="deviceId"/> matters: only a change of the chosen device's, from
    /// plugged in to away or back.</summary>
    public bool StateChanged(string deviceId, bool active)
    {
        if (chosenId is null || deviceId != chosenId)
        {
            return false;
        }

        lock (gate)
        {
            bool changed = onChosen != active;
            onChosen = active;
            return changed;
        }
    }
}
