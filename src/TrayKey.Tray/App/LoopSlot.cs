// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>One background loop that runs while something is wanted and is told to stop when it is not: the live notes'. Starting is
/// immediate; stopping cancels the loop and lets it end on its own, and nothing on the caller's (the UI) thread waits for it.</summary>
internal sealed class LoopSlot : IDisposable
{
    private readonly Lock gate = new();
    private CancellationTokenSource? cancellation;
    private Task? running;

    /// <summary>Starts <paramref name="run"/> if it is <paramref name="wanted"/> and not running, and stops the running one if it is not
    /// wanted.</summary>
    public void Match(bool wanted, Func<CancellationToken, Task> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        lock (gate)
        {
            if (wanted && running is null)
            {
                cancellation = new CancellationTokenSource();
                CancellationToken token = cancellation.Token;
                running = Task.Run(() => run(token), token);
                return;
            }

            if (wanted || running is null)
            {
                return;
            }
        }

        _ = StopAsync();      // the loop ends on its own; nothing waits for it here, on the UI thread
    }

    /// <summary>Cancels a loop still running, without waiting for it: the host that owns the slot is going away (<see cref="StopAsync"/>
    /// is the way to wait).</summary>
    public void Dispose()
    {
        lock (gate)
        {
            cancellation?.Cancel();
            cancellation?.Dispose();
            (cancellation, running) = (null, null);
        }
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? toCancel;
        Task? toAwait;
        lock (gate)
        {
            (toCancel, toAwait) = (cancellation, running);
            (cancellation, running) = (null, null);
        }

        if (toCancel is null || toAwait is null)
        {
            return;
        }

        await toCancel.CancelAsync().ConfigureAwait(false);
        try
        {
            await toAwait.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The expected way out.
        }
        finally
        {
            toCancel.Dispose();
        }
    }
}
