// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Cli;

namespace TrayKey.Tests;

/// <summary>The flags that listen to the microphone: what they mean alone, and the command lines that cannot be used.</summary>
public class CommandLineOptionsTests
{
    private static CommandLineOptions? Parse(params string[] args)
    {
        TextWriter before = Console.Error;
        Console.SetError(TextWriter.Null);      // the refusals are said on the error stream; the tests read the answer
        try
        {
            return CommandLineOptions.Parse(args);
        }
        finally
        {
            Console.SetError(before);
        }
    }

    [Fact]
    public void WithoutTheMicrophoneFlags_NothingAboutTheMicrophoneIsOn()
    {
        CommandLineOptions options = Parse()!;

        Assert.False(options.Microphone);
        Assert.False(options.Levels);
        Assert.Null(options.MicrophoneProcessing);
    }

    [Fact]
    public void Mic_ListensToTheMicrophone_AndSaysNothingElse()
    {
        CommandLineOptions options = Parse("--mic")!;

        Assert.True(options.Microphone);
        Assert.False(options.Levels);
        Assert.Null(options.MicrophoneProcessing);
        Assert.Equal(0, options.DurationSeconds);
    }

    [Fact]
    public void MicWithLevelsAndADuration_IsTheCommandOfTheAcceptanceRun()
    {
        CommandLineOptions options = Parse("--mic", "--levels", "--duration", "10")!;

        Assert.True(options.Microphone);
        Assert.True(options.Levels);
        Assert.Equal(10, options.DurationSeconds);
    }

    [Theory]
    [InlineData("raw", MicrophoneProcessing.Raw)]
    [InlineData("windows", MicrophoneProcessing.Windows)]
    public void MicProcessing_SaysWhetherWindowsProcessesTheSound(string value, MicrophoneProcessing expected)
    {
        CommandLineOptions options = Parse("--mic", "--mic-processing", value)!;

        Assert.Equal(expected, options.MicrophoneProcessing);
    }

    [Fact]
    public void MicProcessing_WithAValueThatIsNeitherRawNorWindows_IsRefused()
    {
        Assert.Null(Parse("--mic", "--mic-processing", "loud"));
        Assert.Null(Parse("--mic", "--mic-processing"));
    }

    [Theory]
    [InlineData("--mic", "--file", "song.wav")]
    [InlineData("--file", "song.wav", "--mic")]
    [InlineData("--mic", "--eval", "folder")]
    [InlineData("--mic", "--beats")]
    public void TheMicrophone_CannotBeCombinedWithAFile_AnEvaluationOrThePulse_AUsageError(params string[] args)
    {
        Assert.Null(Parse(args));
    }

    [Theory]
    [InlineData("--levels")]
    [InlineData("--mic-processing", "windows")]
    [InlineData("--mic-processing", "raw")]
    public void TheFlagsThatBelongToTheMicrophone_AreRefusedWithoutIt(params string[] args)
    {
        Assert.Null(Parse(args));
    }

    [Fact]
    public void AsMicrophone_PlaysFilesThroughTheStage_WithOrWithoutOverrides()
    {
        CommandLineOptions file = Parse("--file", "song.wav", "--as-microphone", "--mic-gate", "-65", "--mic-target", "-24")!;
        CommandLineOptions evaluation = Parse("--eval", "folder", "--as-microphone")!;

        Assert.True(file.AsMicrophone);
        MicrophoneLevelOptions stage = Assert.IsType<MicrophoneLevelOptions>(file.ReplayStage);
        Assert.Equal(-65, stage.GateDb);
        Assert.Equal(-24, stage.TargetDb);
        Assert.Equal(new MicrophoneLevelOptions(), Assert.IsType<MicrophoneLevelOptions>(evaluation.ReplayStage));
    }

    [Fact]
    public void AnEvaluationsSettings_SayThatTheAudioWentThroughTheStage_AndWithWhatConstants()
    {
        Assert.Equal("defaults", Parse("--eval", "folder")!.EvalSettings);
        Assert.Equal("--as-microphone", Parse("--eval", "folder", "--as-microphone")!.EvalSettings);
        Assert.Equal("--as-microphone --mic-gate -65 --mic-target -24",
            Parse("--eval", "folder", "--as-microphone", "--mic-gate", "-65", "--mic-target", "-24")!.EvalSettings);
    }

    [Fact]
    public void ASession_CanReplayAFile_AsWellAsAnEvaluation()
    {
        CommandLineOptions file = Parse("--file", "song.wav", "--session")!;

        Assert.Equal(TrackContinuity.Playing, file.ReplayContinuity);
        Assert.Equal(TrackContinuity.None, Parse("--file", "song.wav")!.ReplayContinuity);
        Assert.Null(Parse("--session"));
    }

    [Fact]
    public void WithoutAsMicrophone_AReplayGetsNoStage_EvenWithOverridesForTheLiveMicrophone()
    {
        Assert.Null(Parse("--file", "song.wav")!.ReplayStage);
        CommandLineOptions live = Parse("--mic", "--mic-gate", "-60")!;

        Assert.Null(live.ReplayStage);
        Assert.Equal(-60, live.StageOptions.GateDb);
        Assert.Equal(new MicrophoneLevelOptions().TargetDb, live.StageOptions.TargetDb);
    }

    [Fact]
    public void TheRoomsFloor_CanBeSetOrTurnedOff_ForAReplayOrTheLiveMicrophone()
    {
        MicrophoneLevelOptions set = Parse("--file", "song.wav", "--as-microphone", "--mic-floor", "14", "--mic-share", "0.02", "--mic-sustain", "2")!
            .ReplayStage!;
        MicrophoneLevelOptions off = Parse("--eval", "folder", "--as-microphone", "--mic-floor", "off")!.ReplayStage!;
        MicrophoneLevelOptions live = Parse("--mic", "--mic-share", "0.005")!.StageOptions;

        Assert.Equal(14, set.AboveFloorDb);
        Assert.Equal(0.02, set.MusicShare);
        Assert.Equal(2, set.SustainSeconds);
        Assert.Equal(new MicrophoneLevelOptions().SustainSeconds, live.SustainSeconds);
        Assert.True(set.RoomFloorEnabled);
        Assert.False(off.RoomFloorEnabled);
        Assert.Equal(0.005, live.MusicShare);
        Assert.Equal(new MicrophoneLevelOptions().AboveFloorDb, live.AboveFloorDb);
    }

    [Fact]
    public void AnEvaluationsSettings_SayWhatTheRoomsFloorWas()
    {
        Assert.Equal("--as-microphone --mic-floor off", Parse("--eval", "folder", "--as-microphone", "--mic-floor", "off")!.EvalSettings);
        Assert.Equal("--as-microphone --mic-floor 12 --mic-share 0.02 --mic-sustain 2",
            Parse("--eval", "folder", "--as-microphone", "--mic-floor", "12", "--mic-share", "0.02", "--mic-sustain", "2")!.EvalSettings);
    }

    [Theory]
    [InlineData("--mic-floor", "10")]
    [InlineData("--mic-share", "0.01")]
    [InlineData("--mic-sustain", "2")]
    [InlineData("--mic", "--mic-sustain", "-1")]
    [InlineData("--mic", "--mic-share", "0")]
    [InlineData("--mic", "--mic-share", "1.5")]
    [InlineData("--mic", "--mic-floor", "-3")]
    public void TheRoomsFloorFlags_AreRefusedWithoutAStageOrWithNonsense(params string[] args)
    {
        Assert.Null(Parse(args));
    }

    [Theory]
    [InlineData("--as-microphone")]
    [InlineData("--mic-gate", "-65")]
    [InlineData("--mic-target", "-18")]
    public void TheStagesFlags_AreRefusedWithNothingToApplyThemTo(params string[] args)
    {
        Assert.Null(Parse(args));
    }

    [Theory]
    [InlineData("--mic", "--as-microphone")]
    [InlineData("--file", "song.wav", "--as-microphone", "--mic-gate", "3")]
    [InlineData("--mic", "--mic-target", "6")]
    [InlineData("--mic", "--mic-gate", "loud")]
    public void TheStage_CannotBeAskedForTwice_OrAtALevelAboveFullScale_OrWithoutANumber(params string[] args)
    {
        Assert.Null(Parse(args));
    }

    [Fact]
    public void TheUsage_SaysWhatTheMicrophoneFlagsDo()
    {
        TextWriter before = Console.Out;
        using var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            CommandLineUsage.Print();
        }
        finally
        {
            Console.SetOut(before);
        }

        string usage = captured.ToString();
        Assert.Contains("traykey --mic", usage, StringComparison.Ordinal);
        Assert.Contains("--mic-processing <raw|windows>", usage, StringComparison.Ordinal);
        Assert.Contains("--levels", usage, StringComparison.Ordinal);
        Assert.Contains("--as-microphone", usage, StringComparison.Ordinal);
        Assert.Contains("--mic-gate <dBFS>, --mic-target <dBFS>", usage, StringComparison.Ordinal);
    }
}
