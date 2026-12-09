// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

public sealed class OrderedWorkTests
{
    [Fact]
    public void Results_ComeBackInTheItemsOrder_WhateverOrderTheyFinishIn()
    {
        int[] items = [.. Enumerable.Range(0, 40)];
        object[] workers = [new(), new(), new(), new()];

        // Early items take longest, so they finish last.
        int[] results = OrderedWork.Run(items, workers, (item, _) =>
        {
            Thread.Sleep((40 - item) % 7);
            return item * 10;
        });

        Assert.Equal(items.Select(i => i * 10), results);
    }

    [Fact]
    public void AWorker_IsNeverUsedByTwoThreadsAtOnce_AndEveryItemRunsOnce()
    {
        int[] items = [.. Enumerable.Range(0, 60)];
        Worker[] workers = [new(), new(), new(), new(), new()];
        int[] runs = new int[items.Length];

        OrderedWork.Run(items, workers, (item, worker) =>
        {
            worker.Enter();
            Interlocked.Increment(ref runs[item]);
            Thread.Sleep(item % 3);
            worker.Leave();
            return item;
        });

        Assert.All(runs, count => Assert.Equal(1, count));
        Assert.All(workers, worker => Assert.False(worker.Overlapped));
        Assert.Equal(items.Length, workers.Sum(w => w.Uses));
    }

    [Fact]
    public void Finished_SeesEveryResult_OneCallAtATime()
    {
        int[] items = [.. Enumerable.Range(0, 30)];
        object[] workers = [new(), new(), new()];
        var seen = new List<int>();
        int inside = 0;
        bool overlapped = false;

        OrderedWork.Run(items, workers, (item, _) => item, result =>
        {
            overlapped |= Interlocked.Increment(ref inside) > 1;
            seen.Add(result);
            Thread.Sleep(1);
            Interlocked.Decrement(ref inside);
        });

        Assert.False(overlapped);
        Assert.Equal(items, seen.Order());
    }

    [Fact]
    public void Replays_WithSeveralWorkers_GiveWhatOneWorkerGives()
    {
        // The --eval --jobs case: each worker owns a detector, and every track's display must come out the same as
        // when one detector replays them all in turn.
        MusicalKey[] keys = [.. Enumerable.Range(0, 12).Select(i => MusicalKey.FromIndex(i * 2))];
        float[][] tracks =
        [
            .. keys.Select((key, i) =>
            {
                var coder = new FakeKeyDetector();
                return (float[])[.. coder.Encode(key, 20 + i), .. coder.Encode(keys[(i + 5) % keys.Length], 10)];
            }),
        ];

        string[] Replay(int workerCount)
        {
            FakeKeyDetector[] detectors = [.. Enumerable.Range(0, workerCount).Select(_ => new FakeKeyDetector())];
            return OrderedWork.Run(tracks, detectors, (samples, detector) =>
            {
                IReadOnlyList<TimedReading> readings = AudioReplay.Run(samples, detector, 15);
                return string.Join(";", readings.Select(r => $"{r.AtSeconds}:{r.Reading.Key?.Key}:{r.Reading.Key?.Confidence}"));
            });
        }

        string[] one = Replay(1);
        Assert.Equal(one, Replay(4));
        Assert.Equal(one, Replay(12));
    }

    [Fact]
    public void OneWorker_RunsOnTheCallingThread()
    {
        int caller = Environment.CurrentManagedThreadId;
        int[] threads = OrderedWork.Run([1, 2, 3], [new object()], (_, _) => Environment.CurrentManagedThreadId);

        Assert.All(threads, thread => Assert.Equal(caller, thread));
    }

    [Fact]
    public void AFailure_IsThrownAsItself()
    {
        var failure = Assert.Throws<InvalidOperationException>(() => OrderedWork.Run(
            [.. Enumerable.Range(0, 10)], [new object(), new object()],
            (int item, object _) => item == 7 ? throw new InvalidOperationException("track 7") : item));

        Assert.Equal("track 7", failure.Message);
    }

    [Fact]
    public void NoWorkers_IsRefused() =>
        Assert.Throws<ArgumentException>(() => OrderedWork.Run([1], Array.Empty<object>(), (int item, object _) => item));

    [Fact]
    public void NoItems_GiveNoResults() =>
        Assert.Empty(OrderedWork.Run(Array.Empty<int>(), [new object(), new object()], (int item, object _) => item));

    private sealed class Worker
    {
        private int active;

        public bool Overlapped { get; private set; }

        public int Uses { get; private set; }

        public void Enter()
        {
            if (Interlocked.Increment(ref active) > 1)
            {
                Overlapped = true;
            }

            Uses++;
        }

        public void Leave() => Interlocked.Decrement(ref active);
    }
}
