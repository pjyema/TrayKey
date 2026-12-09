// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Tests;

/// <summary>How much the display flapped: the number that turns "it follows each chord" into something to measure.</summary>
public class KeyChangeCountTests
{
    private static readonly MusicalKey CMajor = KeyNotation.Parse("C major");
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");
    private static readonly MusicalKey DMajor = KeyNotation.Parse("D major");

    private static TimedReading At(double seconds, MusicalKey? key, ListeningState state = ListeningState.Listening, bool settled = true) =>
        new(seconds, new ListeningReading(
            state, key is { } k ? new KeyEstimate(k, 0.8, 0.9, settled, 20) : null, null, null, null, 15, -20,
            TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.FromSeconds(5)));

    private static TimedReading Restart(double seconds, MusicalKey? key) =>
        new(seconds, new ListeningReading(
            ListeningState.Listening, key is { } k ? new KeyEstimate(k, 0.8, 0.9, true, 20) : null, null, null, null, 15, -20,
            TimeSpan.Zero, TimeSpan.Zero, true, TimeSpan.FromSeconds(5)));

    [Fact]
    public void ARestartBeforeAnyKeyWasShown_IsNotOneInsideTheTrack_ButARestartAfterwardsIs()
    {
        TimedReading[] readings =
            [Restart(0, key: null), At(5, CMajor, settled: false), At(10, CMajor), Restart(15, CMajor), At(20, CMajor), Restart(25, null)];

        Assert.Equal(2, ReplayStatistics.RestartsAfterTheFirstKey(readings));
        Assert.Equal(0, ReplayStatistics.RestartsAfterTheFirstKey([Restart(0, null), At(5, CMajor), At(10, CMajor)]));
        Assert.Equal(0, ReplayStatistics.RestartsAfterTheFirstKey([]));
    }

    [Fact]
    public void ASteadyKey_HasNoChanges()
    {
        TimedReading[] readings = [At(5, CMajor, settled: false), At(10, CMajor), At(15, CMajor), At(20, CMajor)];

        ReplayStatistics statistics = ReplayStatistics.From(readings, 25);

        Assert.Equal(0, statistics.KeyChanges);
        Assert.Equal(0, statistics.KeyChangesPerMinute);
        Assert.Equal(20, statistics.KeyDisplaySeconds);
    }

    [Fact]
    public void EachSwitchOfTheDisplayedKey_IsOneChange_SettledOrNot()
    {
        // C, then A minor provisionally, then back to C, then D: three changes in 30 s of display.
        TimedReading[] readings = [At(0, CMajor), At(10, AMinor, settled: false), At(20, CMajor), At(25, DMajor)];

        ReplayStatistics statistics = ReplayStatistics.From(readings, 30);

        Assert.Equal(3, statistics.KeyChanges);
        Assert.Equal(30, statistics.KeyDisplaySeconds);
        Assert.Equal(6, statistics.KeyChangesPerMinute!.Value, 6);
    }

    [Fact]
    public void AKeyThatComesBackAfterARestart_IsNotAChange_ButADifferentOneIs()
    {
        // Buffering after a restart shows no key at all: the change is counted against the last key that was shown.
        TimedReading[] readings =
        [
            At(0, CMajor), At(5, CMajor),
            At(10, null, ListeningState.Buffering), At(15, CMajor),          // same key after a restart
            At(20, null, ListeningState.Buffering), At(25, AMinor),          // another key after a restart
        ];

        ReplayStatistics statistics = ReplayStatistics.From(readings, 30);

        Assert.Equal(1, statistics.KeyChanges);
        Assert.Equal(20, statistics.KeyDisplaySeconds);                       // the two Buffering stretches show nothing
    }

    [Fact]
    public void WhileNothingIsPlaying_NoKeyIsOnDisplay_SoNoTimeCountsAndNoChange()
    {
        // Idle readings hold the last key dimmed ("Last heard"): that is not a key being shown for music.
        TimedReading[] readings = [At(0, CMajor), At(10, CMajor, ListeningState.Idle), At(30, CMajor)];

        ReplayStatistics statistics = ReplayStatistics.From(readings, 40);

        Assert.Equal(0, statistics.KeyChanges);
        Assert.Equal(20, statistics.KeyDisplaySeconds);                       // 0-10 and 30-40
    }

    [Fact]
    public void WithNoKeyEverShown_ThereIsNoRate()
    {
        TimedReading[] readings = [At(0, null, ListeningState.Buffering), At(5, null, ListeningState.Buffering)];

        ReplayStatistics statistics = ReplayStatistics.From(readings, 10);

        Assert.Null(statistics.KeyChangesPerMinute);
    }
}
