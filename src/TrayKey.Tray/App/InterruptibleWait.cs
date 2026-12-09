// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>A wait that someone can cut short, and that remembers being asked while nothing was waiting. The listening loop analyses, then sleeps
/// until the next analysis is due, and opening the panel should end that sleep at once. But the loop is not always asleep then: a request
/// during an analysis finds no sleep to cut short, and one that only cancelled the sleep in progress would be lost. So a request is also a
/// flag, which the next wait looks at before it begins and which the next piece of work clears (<see cref="Acknowledge"/>). Each side
/// publishes before it looks, with a full fence between, so one of them always sees the other.</summary>
internal sealed class InterruptibleWait
{
    private int requested;
    private CancellationTokenSource? sleeping;

    public void Interrupt()
    {
        Interlocked.Exchange(ref requested, 1);
        try
        {
            Volatile.Read(ref sleeping)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The wait had just ended by itself; what it was followed by is the work that was asked for.
        }
    }

    public void Acknowledge() => Interlocked.Exchange(ref requested, 0);

    /// <summary>Runs <paramref name="wait"/>, which <see cref="Interrupt"/> cancels, or not at all if a request is already waiting; only
    /// <paramref name="cancellation"/> makes it throw.</summary>
    public async Task WaitAsync(Func<CancellationToken, Task> wait, CancellationToken cancellation)
    {
        using CancellationTokenSource own = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        Interlocked.Exchange(ref sleeping, own);
        try
        {
            if (Volatile.Read(ref requested) == 1)
            {
                return;
            }

            await wait(own.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            // Interrupt: the wait was cut short on purpose.
        }
        finally
        {
            Interlocked.Exchange(ref sleeping, null);
        }
    }
}
