// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio;

/// <summary>Turns the exception a capture start threw into the problem the person is told about. Pure, so each case is a test.</summary>
public static class CaptureErrors
{
    /// <summary>E_ACCESSDENIED: what Windows gives an app that may not use the microphone (its privacy setting is off, or a policy
    /// says so).</summary>
    internal const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>E_NOTFOUND (ERROR_NOT_FOUND): <c>GetDefaultAudioEndpoint</c> found no device of that kind: no microphone is plugged in
    /// or enabled.</summary>
    internal const int NotFound = unchecked((int)0x80070490);

    /// <summary>The problem a failed start of <paramref name="source"/> is. This PC's sound has one answer, as it always had; the microphone
    /// has three: blocked, no microphone, and anything else (in use by an exclusive program, a driver that failed).</summary>
    public static CaptureProblem Classify(Exception exception, AudioSource source)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (source == AudioSource.ThisPc)
        {
            return CaptureProblem.NoUsableDevice;
        }

        return IsBlocked(exception) ? CaptureProblem.MicrophoneBlocked
            : IsNotFound(exception) ? CaptureProblem.NoMicrophone
            : CaptureProblem.MicrophoneUnavailable;
    }

    /// <summary>Whether the start was refused: a retry would be refused again, so the supervisor does not make one.</summary>
    public static bool IsBlocked(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Chain(exception).Any(error => error is UnauthorizedAccessException || error.HResult == AccessDenied);
    }

    /// <summary>Whether there is no device to start.</summary>
    public static bool IsNotFound(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Chain(exception).Any(error => error.HResult == NotFound);
    }

    /// <summary>The exception and everything it wraps, all of an <see cref="AggregateException"/>'s: NAudio and the runtime wrap a COM failure
    /// in their own exception.</summary>
    private static IEnumerable<Exception> Chain(Exception exception)
    {
        yield return exception;
        IEnumerable<Exception> wrapped = exception is AggregateException aggregate
            ? aggregate.InnerExceptions
            : exception.InnerException is null ? [] : [exception.InnerException];
        foreach (Exception child in wrapped)
        {
            foreach (Exception deeper in Chain(child))
            {
                yield return deeper;
            }
        }
    }
}
