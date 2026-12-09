// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The wait the listening loop sleeps in between analyses, which opening the panel cuts short. The case that matters is a
/// request that arrives while an analysis is running, when there is no sleep to cut: it must not be lost.
/// </summary>
public class InterruptibleWaitTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    private static Task Forever(CancellationToken token) => Task.Delay(Timeout.Infinite, token);

    [Fact]
    public async Task ARequestDuringTheWait_EndsIt()
    {
        var wait = new InterruptibleWait();
        Task waiting = wait.WaitAsync(Forever, CancellationToken.None);
        Assert.False(waiting.IsCompleted);

        wait.Interrupt();

        await waiting.WaitAsync(Generous, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ARequestWhileNothingWaits_IsKept_AndTheNextWaitDoesNotBegin()
    {
        var wait = new InterruptibleWait();
        wait.Acknowledge();           // the analysis starts...
        wait.Interrupt();             // ...and the panel opens while it runs
        bool slept = false;

        await wait.WaitAsync(_ => { slept = true; return Forever(_); }, CancellationToken.None).WaitAsync(Generous,
            TestContext.Current.CancellationToken);

        Assert.False(slept);          // the sleep is skipped: another analysis is due now
    }

    [Fact]
    public async Task ARequestMadeBeforeTheWorkStarted_IsAnsweredByTheWork()
    {
        var wait = new InterruptibleWait();
        wait.Interrupt();
        wait.Acknowledge();           // the analysis that starts now already includes what was asked for
        using var stop = new CancellationTokenSource();

        Task waiting = wait.WaitAsync(Forever, stop.Token);
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.False(waiting.IsCompleted);      // so the wait is a real one, not a second analysis at once
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task ARequestIsAnsweredOnce_NotOnEveryWaitAfterIt()
    {
        var wait = new InterruptibleWait();
        wait.Interrupt();
        await wait.WaitAsync(Forever, CancellationToken.None).WaitAsync(Generous, TestContext.Current.CancellationToken);      // skipped
        wait.Acknowledge();                                                             // the next analysis
        using var stop = new CancellationTokenSource();

        Task waiting = wait.WaitAsync(Forever, stop.Token);
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.False(waiting.IsCompleted);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task ShuttingDown_StillEndsTheWaitWithACancellation()
    {
        var wait = new InterruptibleWait();
        using var stop = new CancellationTokenSource();
        Task waiting = wait.WaitAsync(Forever, stop.Token);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task AWaitThatEndedByItself_IsNotDisturbedByALateRequest()
    {
        var wait = new InterruptibleWait();
        await wait.WaitAsync(_ => Task.CompletedTask, CancellationToken.None);

        var late = Record.Exception(wait.Interrupt);      // the sleep's source is gone; asking must not throw

        Assert.Null(late);
    }

    [Fact]
    public async Task ARequestFromAnotherThread_AlwaysEndsTheWait()
    {
        var wait = new InterruptibleWait();
        for (int round = 0; round < 200; round++)
        {
            wait.Acknowledge();
            Task waiting = wait.WaitAsync(Forever, CancellationToken.None);
            await Task.Run(wait.Interrupt, TestContext.Current.CancellationToken);
            await waiting.WaitAsync(Generous, TestContext.Current.CancellationToken);
        }
    }
}
