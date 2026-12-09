// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>How the sound this PC plays reaches the person: no Windows call says how long it takes, but how it travels says whether there is a
/// delay no program can see. A wired or built-in output plays the sound when the loopback stamp says it will; a Bluetooth one plays it a tenth
/// of a second or more later (<see cref="OutputConnections"/>).</summary>
public enum OutputConnection
{
    /// <summary>Not known: nothing was asked yet, the sound is the microphone's, or Windows would not say.</summary>
    Unknown,

    /// <summary>Built in, or on a cable: the speakers, the headphone jack, a USB or HDMI device.</summary>
    Wired,

    /// <summary>On Bluetooth, classic or low energy.</summary>
    Bluetooth,
}
