// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The microphone stage with the room's floor: a room with only its own sound, at any level a room has, comes out as silence, and music
/// above it comes out as music, however the audio is cut into blocks.</summary>
public class MicrophoneRoomTests
{
    private const int Rate = 22050;

    private static float[] Through(MicrophoneLevel stage, float[] audio, int block = Rate / 100)
    {
        var heard = new List<float>();
        for (int at = 0; at < audio.Length; at += block)
        {
            heard.AddRange(stage.Process(audio.AsSpan(at, Math.Min(block, audio.Length - at))));
        }

        return [.. heard];
    }

    [Theory]
    [InlineData(-45, 1)]
    [InlineData(-55, 2)]
    [InlineData(-62, 3)]
    [InlineData(-68, 4)]
    public void ARoomWithOnlyItsOwnSound_ComesOutAsZeros_AfterItsFirstFiveSeconds(double db, int seed)
    {
        var stage = new MicrophoneLevel(Rate);

        float[] heard = Through(stage, RoomFloorTests.Room(db, 20, seed));

        Assert.All(heard.Skip(5 * Rate), sample => Assert.Equal(0f, sample));
        Assert.False(stage.IsMusic);
        Assert.Equal(0, stage.GainDb);
    }

    [Fact]
    public void WithoutTheFloor_TheSameRoomIsLiftedToMusic_WhichIsWhatTheFloorIsFor()
    {
        var stage = new MicrophoneLevel(Rate, new MicrophoneLevelOptions { RoomFloorEnabled = false });

        float[] heard = Through(stage, RoomFloorTests.Room(-55, 20, 2));

        Assert.True(stage.IsMusic);
        Assert.True(stage.GainDb > 30, "the room was brought up to a music level");
        Assert.True(SignalLevel.Rms(heard.AsSpan(10 * Rate)) > 0.05);
    }

    [Fact]
    public void MusicTenDecibelsAboveTheRoom_PassesOnceItHasLastedTheSustain_AndIsBroughtToALevel()
    {
        var stage = new MicrophoneLevel(Rate);
        float[] audio = RoomFloorTests.Mixed(RoomFloorTests.Room(-55, 20), RoomFloorTests.Music(-45, 10), otherStart: 10 * Rate);

        float[] heard = Through(stage, audio);

        // the room alone, then the music, which is held back for the two seconds it takes to be told from an event of the room
        Assert.All(heard.Take((int)(11.8 * Rate)).Skip(5 * Rate), sample => Assert.Equal(0f, sample));
        Assert.True(SignalLevel.Rms(heard.AsSpan((int)(12.5 * Rate), Rate)) > 0, "and it is heard from then on");
        Assert.True(stage.IsMusic);
        Assert.True(stage.GainDb > 0);
    }

    [Fact]
    public void ABriefEventInARoom_IsNeverHeard_ThoughItStandsWellAboveTheFloor()
    {
        var stage = new MicrophoneLevel(Rate);
        float[] audio = RoomFloorTests.Mixed(RoomFloorTests.Room(-55, 20), RoomFloorTests.Music(-40, 1), otherStart: 10 * Rate);

        float[] heard = Through(stage, audio);

        Assert.All(heard.Skip(5 * Rate), sample => Assert.Equal(0f, sample));
        Assert.False(stage.IsMusic);
        Assert.Equal(0, stage.GainDb);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(441)]
    [InlineData(4410)]
    public void TheOutput_IsTheSameWhateverTheBlockSizes(int block)
    {
        float[] audio = RoomFloorTests.Mixed(RoomFloorTests.Room(-55, 14), RoomFloorTests.Music(-45, 6), otherStart: 8 * Rate);

        float[] reference = Through(new MicrophoneLevel(Rate), audio, Rate / 100);
        float[] split = Through(new MicrophoneLevel(Rate), audio, block);

        Assert.Equal(reference.Length, split.Length);
        for (int i = 0; i < reference.Length; i++)
        {
            Assert.Equal(reference[i], split[i], 1e-6);
        }
    }

    [Fact]
    public void AFrameOfInfinities_PoisonsNeitherTheFloorNorTheGain()
    {
        var stage = new MicrophoneLevel(Rate);
        float[] audio = RoomFloorTests.Mixed(RoomFloorTests.Room(-55, 14), RoomFloorTests.Music(-45, 6), otherStart: 8 * Rate);
        Array.Fill(audio, float.PositiveInfinity, 3 * Rate, Rate / 100);

        float[] heard = Through(stage, audio);

        Assert.All(heard, sample => Assert.True(float.IsFinite(sample)));
        Assert.True(double.IsFinite(stage.GainDb));
        Assert.True(double.IsFinite(stage.RoomShare));
        Assert.True(SignalLevel.Rms(heard.AsSpan((int)(11.5 * Rate), Rate)) > 0, "and the music is still heard");
    }

    [Fact]
    public void ARateTooLowForTheFloorsBand_GetsTheStageWithoutOne_InsteadOfAnError()
    {
        var stage = new MicrophoneLevel(4000);

        Assert.True(stage.AboveTheRoom);
        Assert.Equal(0, stage.RoomShare);
        Assert.Equal(400, stage.Process(new float[400]).Length);       // whole frames of 10 ms come back, as at any rate
    }

    [Fact]
    public void TheFloorCanBeLeftOutOfTheOptions_AndThenTheStageIsTheGateAlone()
    {
        var stage = new MicrophoneLevel(Rate, new MicrophoneLevelOptions { RoomFloorEnabled = false });

        Assert.True(stage.AboveTheRoom);
        Assert.Equal(0, stage.RoomShare);
    }
}
