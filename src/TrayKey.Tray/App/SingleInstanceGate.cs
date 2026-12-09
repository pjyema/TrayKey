// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>The right to be the one copy of the app that runs, held until it is disposed or the process ends. A copy started because the last
/// one crashed may have to wait for it: the old process is still being closed by Windows when the new one starts, and a process that ends
/// while it holds the right leaves it abandoned, which counts as free.</summary>
internal sealed class SingleInstanceGate : IDisposable
{
    private readonly Mutex mutex;

    private SingleInstanceGate(Mutex mutex) => this.mutex = mutex;

    /// <summary>The gate called <paramref name="name"/>, or null if another copy holds it for the whole of <paramref name="wait"/>
    /// (no wait at all if it is zero).</summary>
    internal static SingleInstanceGate? TryEnter(string name, TimeSpan wait)
    {
        var mutex = new Mutex(initiallyOwned: true, name, out bool created);
        if (!created)
        {
            bool owned;
            try
            {
                owned = wait > TimeSpan.Zero && mutex.WaitOne(wait);
            }
            catch (AbandonedMutexException)
            {
                // The copy that held it ended without letting go, which is how a crashed one leaves it; the wait has given it to this copy.
                owned = true;
            }

            if (!owned)
            {
                mutex.Dispose();
                return null;
            }
        }

        return new SingleInstanceGate(mutex);
    }

    public void Dispose()
    {
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Taken by another thread, which cannot happen to the one copy in Main; the process ending lets go of it anyway.
        }

        mutex.Dispose();
    }
}
