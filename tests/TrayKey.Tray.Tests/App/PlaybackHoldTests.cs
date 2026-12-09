// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Listening waits while a song plays, in every order of play, pause, the person's own Pause and a closed window.</summary>
public class PlaybackHoldTests
{
    private readonly List<string> calls = [];
    private bool personPaused;

    private PlaybackHold Hold() => new(
        () => { calls.Add("pause"); return Task.CompletedTask; },
        () => { calls.Add("start"); return Task.CompletedTask; },
        () => personPaused);

    [Fact]
    public async Task PlayingHoldsListening_AndTheEndLetsItGo()
    {
        PlaybackHold hold = Hold();
        await hold.HoldAsync();
        Assert.True(hold.Held);
        await hold.ReleaseAsync();
        Assert.False(hold.Held);
        Assert.Equal(["pause", "start"], calls);
    }

    [Fact]
    public async Task APauseOfThePersonsOwn_BeforePlaying_IsNeverUndone()
    {
        personPaused = true;
        PlaybackHold hold = Hold();
        await hold.HoldAsync();
        await hold.ReleaseAsync();
        Assert.Empty(calls);
        Assert.False(hold.Held);
    }

    [Fact]
    public async Task APauseOfThePersonsOwn_DuringPlaying_StaysPausedAfterwards()
    {
        PlaybackHold hold = Hold();
        await hold.HoldAsync();
        personPaused = true;
        await hold.ReleaseAsync();
        Assert.Equal(["pause"], calls);
    }

    [Fact]
    public async Task APersonResumingDuringPlaying_DoesNotStartListeningUntilThePlayingEnds()
    {
        PlaybackHold hold = Hold();
        personPaused = true;
        await hold.HoldAsync();
        personPaused = false;
        Assert.True(hold.Held);       // the context sees this and does not start the listener on Resume
        await hold.ReleaseAsync();
        Assert.Equal(["start"], calls);
    }

    [Fact]
    public async Task PlayingTwice_HoldsOnce_AndReleasingWithoutAHold_DoesNothing()
    {
        PlaybackHold hold = Hold();
        await hold.ReleaseAsync();
        await hold.HoldAsync();
        await hold.HoldAsync();
        await hold.ReleaseAsync();
        await hold.ReleaseAsync();
        Assert.Equal(["pause", "start"], calls);
    }

    [Fact]
    public async Task AWindowClosedWhilePlaying_ReleasesLikeAnEnd()
    {
        PlaybackHold hold = Hold();
        await hold.HoldAsync();
        await hold.ReleaseAsync();      // the window raises the same "stopped" on close
        Assert.False(hold.Held);
        Assert.Equal(["pause", "start"], calls);
    }

    [Fact]
    public async Task APlayAndAQuickPause_NeverOverlapTheListenersOwnPauseAndStart()
    {
        var gate = new TaskCompletionSource();
        int running = 0;
        int overlapped = 0;
        async Task Slow(string call)
        {
            if (Interlocked.Increment(ref running) > 1)
            {
                overlapped++;
            }

            calls.Add(call);
            await gate.Task;
            _ = Interlocked.Decrement(ref running);
        }

        using var hold = new PlaybackHold(() => Slow("pause"), () => Slow("start"), () => personPaused);
        Task playing = hold.HoldAsync();
        Task stopped = hold.ReleaseAsync();         // before the listener has finished pausing
        gate.SetResult();
        await Task.WhenAll(playing, stopped);

        Assert.Equal(0, overlapped);
        Assert.Equal(["pause", "start"], calls);     // the listener ends running, as nothing plays and nobody paused
    }

    [Fact]
    public async Task APlayThatIsReleasedBeforeItsTurn_NeverPausesAtAll()
    {
        var first = new TaskCompletionSource();
        using var hold = new PlaybackHold(
            async () => { calls.Add("pause"); await first.Task; }, () => { calls.Add("start"); return Task.CompletedTask; }, () => personPaused);
        Task one = hold.HoldAsync();
        Task two = hold.ReleaseAsync();
        Task three = hold.HoldAsync();
        Task four = hold.ReleaseAsync();
        first.SetResult();
        await Task.WhenAll(one, two, three, four);
        Assert.False(hold.Held);
        Assert.Equal("start", calls[^1]);
    }
}
