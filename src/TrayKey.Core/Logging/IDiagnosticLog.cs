// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Logging;

/// <summary>Where the app writes what it did, so that a problem can be explained afterwards. It is local and it
/// is small: nothing here is sent anywhere.</summary>
/// <remarks>
/// A diagnostic log must never be the reason the app fails, so an implementation swallows its own errors.
/// It must also never hold what the person is listening to: no titles, no artists, no audio. Record what
/// the app did, not what it heard. A beta build's log also keeps what the app showed (the key and BPM, never a title or an artist), through
/// <see cref="DiagnosticLogExtensions.Detail"/>.
/// </remarks>
public interface IDiagnosticLog
{
    void Record(string category, string message);

    /// <summary>Whether this log is detailed, as a beta build's is: <see cref="DiagnosticLogExtensions.Detail"/> writes only then. A
    /// release's log stays as small as it was.</summary>
    bool Verbose => false;

    /// <summary>The most recent events of this run, oldest first.</summary>
    IReadOnlyList<DiagnosticEvent> Recent(int count);
}
