// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>Why capture is not running, when it is not and should be. Which problem, never the words: this project has no UI and no language, so
/// the tray says it in the person's. The log keeps its own English lines.</summary>
public enum CaptureProblem
{
    None,

    /// <summary>The session stopped under it (a device unplugged, a driver reset); the supervisor is restarting it.</summary>
    DeviceStopped,

    /// <summary>No output device could be started; the supervisor keeps trying.</summary>
    NoUsableDevice,

    /// <summary>The host could not start listening at all, before capture had anything to report.</summary>
    CouldNotStart,

    /// <summary>Windows' privacy settings (or a policy) do not let the app use the microphone. It is not retried: a refusal would only be
    /// repeated.</summary>
    MicrophoneBlocked,

    /// <summary>There is no microphone to listen to; the supervisor keeps trying, so one plugged in is found.</summary>
    NoMicrophone,

    /// <summary>The microphone could not be opened (in use by a program that has it to itself, a driver that failed); retried every few
    /// seconds.</summary>
    MicrophoneUnavailable,

    /// <summary>The microphone is open and delivers nothing but exact zeros: it is muted, or blocked without an error.</summary>
    MicrophoneSilent,
}
