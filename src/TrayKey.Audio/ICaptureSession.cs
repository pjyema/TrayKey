// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Analysis;

namespace TrayKey.Audio;

/// <summary>
/// One capture of one device: started once, ends once, and is thrown away rather than restarted. It is the seam
/// <see cref="CaptureSupervisor"/> builds its sessions through, so that its restart logic can be tested with a fake instead of a sound card.
/// </summary>
public interface ICaptureSession : IAsyncDisposable
{
    string? DeviceName { get; }

    string? MixFormat { get; }

    /// <summary>How the microphone is captured, "raw" or "Windows" (with Windows' own processing), for the diagnostics; <c>null</c> for this
    /// PC's sound.</summary>
    string? Processing { get; }

    /// <summary>How this PC's sound reaches the person (<see cref="OutputConnection"/>), found as the session starts;
    /// <see cref="OutputConnection.Unknown"/> for the microphone and when Windows would not say.</summary>
    OutputConnection Output => OutputConnection.Unknown;

    /// <summary>The level of the last second the microphone delivered, as it arrived; <c>null</c> for this PC's sound.</summary>
    InputLevel? Level { get; }

    /// <summary>The stage the microphone's audio goes through, for the CLI's <c>--levels</c> (its gain, whether it hears music, how far the
    /// room's floor is exceeded); <c>null</c> for this PC's sound.</summary>
    MicrophoneLevel? Stage => null;

    /// <summary>Raised when the session ends without being disposed, with the exception if it failed.</summary>
    event EventHandler<Exception?>? CaptureStopped;

    /// <summary>Raised when something is wrong with a session that is running, or that stops being wrong: a microphone that delivers only zeros
    /// (<see cref="CaptureProblem.MicrophoneSilent"/>), and <see cref="CaptureProblem.None"/> when it delivers sound again.</summary>
    event EventHandler<CaptureProblem>? ProblemChanged;

    /// <summary>Starts capturing. Throws if the device cannot be captured.</summary>
    Task StartAsync();
}
