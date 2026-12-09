// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>What the app listens to: the sound this PC plays (loopback of the default output), or the sound in the room, from Windows' default
/// microphone. The two are analysed identically; only the capture differs.</summary>
public enum AudioSource
{
    ThisPc,

    Microphone,
}
