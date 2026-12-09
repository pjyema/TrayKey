// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>When the player's output must be made again: an output is bound to the device it was made on, so a song that stopped with a
/// headset that went away must not ask the same dead output when Play is pressed again. The decision only; no test opens a sound device.</summary>
public class FilePlaybackOutputTests
{
    private const string Headset = "{0.0.0.00000000}.{headset}";
    private const string Speakers = "{0.0.0.00000000}.{speakers}";

    [Fact]
    public void AnOutputOnTheDeviceThatIsStillTheDefault_IsKept() =>
        Assert.False(FilePlayback.NeedsNewOutput(faulted: false, Headset, Headset));

    [Fact]
    public void ADefaultOutputThatChanged_MakesTheOutputAgain() =>
        Assert.True(FilePlayback.NeedsNewOutput(faulted: false, Headset, Speakers));

    [Fact]
    public void AnOutputThatStoppedWithAnError_IsMadeAgainEvenOnTheSameDevice() =>
        Assert.True(FilePlayback.NeedsNewOutput(faulted: true, Headset, Headset));

    [Fact]
    public void WhenTheDefaultOutputIsGone_TheOutputIsMadeAgain_AndTheAttemptSaysWhyItFailed() =>
        Assert.True(FilePlayback.NeedsNewOutput(faulted: false, Headset, null));

    [Fact]
    public void WhenWindowsWillNotSayWhichOutputIsTheDefaultAtAll_NothingChangedThatIsKnown() =>
        Assert.False(FilePlayback.NeedsNewOutput(faulted: false, null, null));

    [Fact]
    public void APlayingOutputWhoseSongHasNotMoved_HasStalled() => Assert.True(FilePlayback.HasStalled(playing: true, 60.0, 60.1));

    [Fact]
    public void APlayingOutputWhoseSongHasMovedByTheTimeWaited_IsAnswering() => Assert.False(FilePlayback.HasStalled(playing: true, 60.0, 61.4));

    [Fact]
    public void AnOutputThatIsNotPlaying_CannotStall() => Assert.False(FilePlayback.HasStalled(playing: false, 60.0, 60.0));

    [Fact]
    public void ASeekDuringTheWait_IsNotTakenForAnAnsweringOutput_NorTheSameSpotForAStall()
    {
        // A seek re-arms the wait from where it landed; the check only asks whether the song is still where the wait began.
        Assert.False(FilePlayback.HasStalled(playing: true, 100.0, 101.2));
        Assert.True(FilePlayback.HasStalled(playing: true, 100.0, 100.0));
    }

    [Fact]
    public void TheWaitIsLongEnoughForABluetoothHeadsetToBegin_AndTheProgressAFifthOfWhatTheTimeGives()
    {
        Assert.True(FilePlayback.StallMilliseconds >= 1500);
        Assert.Equal(0.3, FilePlayback.MinimumProgressSeconds);
    }
}
