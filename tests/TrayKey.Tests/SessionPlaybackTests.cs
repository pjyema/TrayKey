// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>When a media session's player is asked whether it plays. Each question to Windows outside the player's own announcement can end the
/// process, so what matters here is how few there are.</summary>
public class SessionPlaybackTests
{
    [Fact]
    public void ReadingWhatIsKnown_AsksNothing()
    {
        int asked = 0;
        var playback = new SessionPlayback(() => ++asked > 0);

        Assert.False(playback.IsPlaying);
        Assert.False(playback.Answered);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void AnAnnouncement_IsRemembered_AndTheSilentQuestionIsNeverPut()
    {
        int asked = 0;
        var playback = new SessionPlayback(() =>
        {
            asked++;
            return true;
        });

        playback.Announced();
        playback.AskIfSilent();

        Assert.True(playback.IsPlaying);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void ASilentPlayer_IsAskedOnce()
    {
        int asked = 0;
        var playback = new SessionPlayback(() =>
        {
            asked++;
            return true;
        });

        playback.AskIfSilent();
        playback.AskIfSilent();

        Assert.True(playback.IsPlaying);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void ASilentPlayerThatCannotAnswer_IsAskedAgain()
    {
        int asked = 0;
        var playback = new SessionPlayback(() => ++asked == 1 ? throw new InvalidOperationException("not ready") : true);

        playback.AskIfSilent();
        Assert.False(playback.Answered);

        playback.AskIfSilent();
        Assert.True(playback.IsPlaying);
    }

    [Fact]
    public void WhatWasKnownBefore_StandsUntilThePlayerIsHeardFrom()
    {
        var playback = new SessionPlayback(() => throw new InvalidOperationException("gone"), playing: true);

        playback.Announced();

        Assert.True(playback.IsPlaying);
        Assert.False(playback.Answered);
    }

    [Fact]
    public void AnAnnouncementThatArrivesWhileAQuestionIsAnswered_IsTheNewerOfTheTwo()
    {
        SessionPlayback? playback = null;
        bool asking = false;
        playback = new SessionPlayback(() =>
        {
            if (asking)
            {
                return false; // the announcement: it has stopped
            }

            asking = true;
            playback!.Announced();
            return true; // the older answer
        });

        playback.AskIfSilent();

        Assert.False(playback.IsPlaying);
    }
}
