// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>What Windows does to the microphone before the app hears it. Raw is the device's own signal, with no noise suppression, echo
/// cancellation or automatic gain, which is what the analysis wants; it is asked for when the device offers it and the app falls back
/// to <see cref="Windows"/> once if it cannot be had. The CLI's <c>--mic-processing windows</c> asks for Windows' own, to compare.</summary>
public enum MicrophoneProcessing
{
    Raw,

    Windows,
}
