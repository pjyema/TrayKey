// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;

namespace TrayKey.Tray.Tests;

/// <summary>The right to be the one running copy: another copy holding it, one that ends without letting go (how a crashed one leaves it) and
/// one that is waited for. The other copy is a thread, since a mutex belongs to the thread that took it.</summary>
public class SingleInstanceGateTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);

    private static string NewName() => $@"Local\TrayKey.Tests.{Guid.NewGuid():N}";

    /// <summary>Takes the gate on a thread of its own and returns once it has it. The returned action ends that thread: with the gate let go
    /// of when <paramref name="letGo"/>, otherwise with the thread still owning it, which leaves it abandoned.</summary>
    private static Action HoldOnAThread(string name, bool letGo)
    {
        var entered = new TaskCompletionSource();
        var end = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            SingleInstanceGate? gate = SingleInstanceGate.TryEnter(name, TimeSpan.Zero);
            entered.SetResult();
            end.Task.Wait();
            if (letGo)
            {
                gate?.Dispose();
            }
        });
        thread.Start();
        entered.Task.Wait();
        return () => end.SetResult();
    }

    [Fact]
    public void WhenNoOtherCopyHoldsIt_TheGateIsTaken()
    {
        using SingleInstanceGate? gate = SingleInstanceGate.TryEnter(NewName(), TimeSpan.Zero);

        Assert.NotNull(gate);
    }

    [Fact]
    public void WhenAnotherCopyHoldsIt_ThereIsNoGate_ForACopyThatDoesNotWait()
    {
        string name = NewName();
        Action end = HoldOnAThread(name, letGo: true);

        SingleInstanceGate? gate = SingleInstanceGate.TryEnter(name, TimeSpan.Zero);
        end();

        Assert.Null(gate);
    }

    [Fact]
    public void ACopyThatWaits_TakesTheGateAsSoonAsTheOtherLetsGo()
    {
        string name = NewName();
        Action end = HoldOnAThread(name, letGo: true);
        _ = Task.Run(async () =>
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            end();
        }, TestContext.Current.CancellationToken);

        var waited = Stopwatch.StartNew();
        using SingleInstanceGate? gate = SingleInstanceGate.TryEnter(name, Long);

        Assert.NotNull(gate);
        Assert.True(waited.Elapsed < TimeSpan.FromSeconds(5), $"It waited {waited.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void ACopyThatWaits_TakesTheGateAnotherCopyLeftAbandoned()
    {
        string name = NewName();
        Action end = HoldOnAThread(name, letGo: false);
        _ = Task.Run(async () =>
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            end();
        }, TestContext.Current.CancellationToken);

        using SingleInstanceGate? gate = SingleInstanceGate.TryEnter(name, Long);

        Assert.NotNull(gate);
    }

    [Fact]
    public void ACopyThatWaits_GivesUpWhenTheOtherNeverLetsGo()
    {
        string name = NewName();
        Action end = HoldOnAThread(name, letGo: true);

        var waited = Stopwatch.StartNew();
        SingleInstanceGate? gate = SingleInstanceGate.TryEnter(name, TimeSpan.FromMilliseconds(300));
        end();

        Assert.Null(gate);
        Assert.True(waited.Elapsed >= TimeSpan.FromMilliseconds(250), $"It gave up after {waited.ElapsedMilliseconds} ms.");
    }
}
