// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>What the supervisor's capture is doing: whether a session is running, the device and its shared-mode mix format (for diagnostics), and
/// why not when it is not and should be; which source it is, and, for the microphone, whether Windows' processing is on ("Windows") or off
/// ("raw"), for the diagnostics; and, for this PC's sound, whether the output is wired or on Bluetooth (the light's automatic delay).</summary>
public sealed record CaptureStatus(
    bool IsCapturing, string? DeviceName, CaptureProblem Problem, string? MixFormat = null, AudioSource Source = AudioSource.ThisPc,
    string? Processing = null, OutputConnection Output = OutputConnection.Unknown);
