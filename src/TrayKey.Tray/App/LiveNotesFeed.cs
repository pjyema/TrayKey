// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>The loop that follows the live notes: measure, say so when the notes changed, sleep until the next measurement is due. Kept
/// apart from <see cref="ListenerHost"/> so it can be tested with a buffer and a fake profiler.</summary>
internal static class LiveNotesFeed
{
    /// <summary>
    /// Runs until <paramref name="cancellation"/> ends it (with <see cref="OperationCanceledException"/>, the expected way out).
    /// <paramref name="heard"/> is called, on the loop's own thread, with the
    /// notes when they changed and with <c>null</c> once when they stop (nothing playing, or not enough music yet): not every measurement,
    /// and never <c>null</c> twice in a row. While nothing plays it sleeps on the buffer's audio and starts no timer.
    /// </summary>
    public static async Task RunAsync(
        LiveNotes live, Action<PitchProfile?> heard, CancellationToken cancellation, Func<long>? clock = null, TimeProvider? timers = null)
    {
        clock ??= () => Environment.TickCount64;
        PitchProfile? last = null;
        while (true)
        {
            // A stop can land just as a wait ends, where the wait no longer sees it: it must still end the loop the promised way.
            cancellation.ThrowIfCancellationRequested();
            LiveNotesReading reading = live.Measure(clock());
            if (Changed(last, reading.Profile))
            {
                heard(reading.Profile);
            }

            last = reading.Profile;
            await live.WaitUntilDueAsync(reading, clock(), timers, cancellation).ConfigureAwait(false);
        }
    }

    private static bool Changed(PitchProfile? last, PitchProfile? now) =>
        (last, now) switch
        {
            (null, null) => false,
            (null, _) or (_, null) => true,
            _ => !last!.AsSpan().SequenceEqual(now!.AsSpan()),
        };
}
