// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>How a microphone is started: in raw mode (no Windows processing: noise suppression, echo cancellation, automatic gain) when the
/// device supports it, and, if that fails for any reason but "blocked" or "no such device", once more without it. A small loop, apart from
/// the recorder so that each path is a test with a fake start.</summary>
public static class MicrophoneStart
{
    /// <summary>Starts with <paramref name="start"/>, given whether to ask for raw mode. Returns what it made and whether it was raw. Raw is
    /// tried first when <paramref name="rawSupported"/>; a failure that says the app is not allowed or the device is not there is thrown at
    /// once, since asking again without raw would be refused or fail the same way; any other failure of the raw start is followed by one start
    /// without it, whose own failure is thrown.</summary>
    public static (T Started, bool Raw) Run<T>(bool rawSupported, Func<bool, T> start)
    {
        ArgumentNullException.ThrowIfNull(start);
        if (!rawSupported)
        {
            return (start(false), false);
        }

        try
        {
            return (start(true), true);
        }
        catch (Exception exception) when (!CaptureErrors.IsBlocked(exception) && !CaptureErrors.IsNotFound(exception))
        {
            return (start(false), false);
        }
    }
}
