// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>Runs one piece of work per item on a fixed set of workers, each of which owns state no two threads may share (a detector's scratch
/// buffers), and returns the results in the items' order whatever order they finished in. This is what makes <c>--eval --jobs</c> report
/// exactly what one worker would.</summary>
public static class OrderedWork
{
    /// <summary>Runs <paramref name="work"/> over <paramref name="items"/>. Each worker takes the next item as it finishes one, so a worker is only
    /// ever used by one thread at a time; with one worker it all happens on the calling thread. <paramref name="finished"/> sees each
    /// result as it lands, one call at a time, for progress lines that should not wait for the slowest item.</summary>
    public static TResult[] Run<TItem, TWorker, TResult>(
        IReadOnlyList<TItem> items, IReadOnlyList<TWorker> workers, Func<TItem, TWorker, TResult> work,
        Action<TResult>? finished = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(workers);
        ArgumentNullException.ThrowIfNull(work);
        if (workers.Count == 0)
        {
            throw new ArgumentException("At least one worker is needed.", nameof(workers));
        }

        var results = new TResult[items.Count];
        if (workers.Count == 1 || items.Count <= 1)
        {
            for (int i = 0; i < items.Count; i++)
            {
                results[i] = work(items[i], workers[0]);
                finished?.Invoke(results[i]);
            }

            return results;
        }

        int next = -1;
        var gate = new Lock();
        Task[] running =
        [
            .. workers.Take(items.Count).Select(worker => Task.Run(() =>
            {
                int i;
                while ((i = Interlocked.Increment(ref next)) < items.Count)
                {
                    TResult result = work(items[i], worker);
                    results[i] = result;
                    if (finished is not null)
                    {
                        lock (gate)
                        {
                            finished(result);
                        }
                    }
                }
            })),
        ];

        try
        {
            Task.WaitAll(running);
        }
        catch (AggregateException aggregate) when (aggregate.InnerExceptions.Count == 1)
        {
            // One failure reads as it would have with one worker.
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(aggregate.InnerExceptions[0]).Throw();
        }

        return results;
    }
}
