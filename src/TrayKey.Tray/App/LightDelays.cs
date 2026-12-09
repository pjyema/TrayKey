// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.App;

/// <summary>How long the key tile's light is held back, which no program can measure for a Bluetooth output but can choose sensibly for each kind of
/// output: the sound a wired or built-in output plays leaves it when the capture's loopback stamp says, and a Bluetooth one a fifth of a second or so
/// later, and what the microphone hears is the room, so there is nothing to wait for.</summary>
internal static class LightDelays
{
    /// <summary>What Automatic waits for a Bluetooth output, in milliseconds: the middle of the 150-250 ms the setting's note has always given for
    /// Bluetooth headphones (the codecs Windows uses, SBC and AAC, are 100-250 ms; no controlled measurement of a PC to headphones exists, so the
    /// owner sets this by eye with their own headphones).</summary>
    internal const int AutomaticBluetoothMilliseconds = 200;

    /// <summary>The delay to hold the light back by: none on the microphone, whatever was chosen; the chosen delay when the person chose one; else
    /// the automatic one for the output.</summary>
    public static int Effective(TraySettings settings, AudioSource source, OutputConnection output)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (source == AudioSource.Microphone)
        {
            return 0;
        }

        if (!settings.AutomaticLightDelay)
        {
            return settings.LightDelayMilliseconds;
        }

        return output == OutputConnection.Bluetooth ? AutomaticBluetoothMilliseconds : 0;
    }
}
