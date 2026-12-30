// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.Core.Song;

namespace TrayKey.Cli;

/// <summary>Reads the arguments into <see cref="CommandLineOptions"/>, a group of related flags at a time, and has
/// <see cref="CommandLineValidation"/> judge what was read.</summary>
internal static class CommandLineParser
{
    /// <summary>What a group of flags did with the flag it was offered.</summary>
    private enum Taken
    {
        /// <summary>Not one of this group's flags, or one without the value it needs.</summary>
        No,

        /// <summary>A flag that stands alone.</summary>
        Flag,

        /// <summary>A flag and the argument after it.</summary>
        FlagAndValue,

        /// <summary>A flag whose value cannot be used, or one that asks for the usage: the command line is refused.</summary>
        Reject,
    }

    private delegate Taken FlagGroup(string flag, string? value, ref CommandLineOptions options);

    private static readonly FlagGroup[] Groups = [Source, Evaluation, Beats, KeyDetector];

    public static CommandLineOptions? Parse(string[] args)
    {
        var options = new CommandLineOptions();

        for (int i = 0; i < args.Length; i++)
        {
            string flag = args[i];
            string? value = i + 1 < args.Length ? args[i + 1] : null;

            Taken taken = Taken.No;
            foreach (FlagGroup group in Groups)
            {
                taken = group(flag, value, ref options);
                if (taken != Taken.No)
                {
                    break;
                }
            }

            switch (taken)
            {
                case Taken.FlagAndValue:
                    i++;
                    break;

                case Taken.Flag:
                    break;

                case Taken.Reject:
                    return null;

                default:
                    Console.Error.WriteLine($"Unrecognised or incomplete argument: {flag}");
                    return null;
            }
        }

        if (CommandLineValidation.Problem(options) is { } problem)
        {
            Console.Error.WriteLine(problem);
            return null;
        }

        return options;
    }

    /// <summary>The flags that name the audio, the smoothing it is judged with and the output, and those of the live and pool modes and of
    /// <c>--help</c>.</summary>
    private static Taken Source(string flag, string? value, ref CommandLineOptions options)
    {
        switch (flag)
        {
            case "--file" or "-f" when value is not null:
                options = options with { FilePath = value };
                return Taken.FlagAndValue;

            case "--eval" or "-e" when value is not null:
                options = options with { EvalPath = value };
                return Taken.FlagAndValue;

            case "--analyse" when value is not null:
                options = options with { AnalysePath = value };
                return Taken.FlagAndValue;

            case "--chords":
                options = options with { Chords = true };
                return Taken.Flag;

            case "--lab" when value is not null:
                options = options with { LabPath = value };
                return Taken.FlagAndValue;

            case "--chord-shift" when TryNumber(value, out double chordShift):
                options = options with { ChordShift = chordShift };
                return Taken.FlagAndValue;

            case "--chord-shortest" when TryNumber(value, out double chordShortest):
                options = options with { ChordShortest = chordShortest };
                return Taken.FlagAndValue;

            case "--chord-fold" when TryNumber(value, out double chordFold):
                options = options with { ChordFold = chordFold };
                return Taken.FlagAndValue;

            case "--chord-fold-share" when TryNumber(value, out double chordFoldShare):
                options = options with { ChordFoldShare = chordFoldShare };
                return Taken.FlagAndValue;

            case "--chord-fold-length" when TryNumber(value, out double chordFoldLength):
                options = options with { ChordFoldLength = chordFoldLength };
                return Taken.FlagAndValue;

            case "--chord-pairs" when TryNumber(value, out double chordPairs):
                options = options with { ChordPairs = chordPairs };
                return Taken.FlagAndValue;

            case "--chord-beats" when TryChordBeats(value, out ChordBeatUse chordBeats):
                options = options with { ChordBeats = chordBeats };
                return Taken.FlagAndValue;

            case "--chord-gain-db" when TryNumber(value, out double chordGain):
                options = options with { ChordGainDb = chordGain };
                return Taken.FlagAndValue;

            case "--chord-detune-cents" when TryNumber(value, out double chordDetune):
                options = options with { ChordDetuneCents = chordDetune };
                return Taken.FlagAndValue;

            case "--json":
                options = options with { Json = true };
                return Taken.Flag;

            case "--sections-eval" when value is not null:
                options = options with { SectionsEvalPath = value };
                return Taken.FlagAndValue;

            case "--splices" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int splices):
                options = options with { Splices = splices };
                return Taken.FlagAndValue;

            case "--window" or "-w" when TryNumber(value, out double window):
                options = options with { WindowSeconds = window };
                return Taken.FlagAndValue;

            case "--interval" or "-i" when TryNumber(value, out double interval):
                options = options with { IntervalSeconds = interval };
                return Taken.FlagAndValue;

            case "--duration" or "-d" when TryNumber(value, out double duration):
                options = options with { DurationSeconds = duration };
                return Taken.FlagAndValue;

            case "--memory" when TryNumber(value, out double memory):
                options = options with { MemorySeconds = memory };
                return Taken.FlagAndValue;

            case "--margin" when TryNumber(value, out double margin):
                options = options with { SwitchMargin = margin };
                return Taken.FlagAndValue;

            case "--settle" when TryNumber(value, out double settle):
                options = options with { SettledEvidenceSeconds = settle };
                return Taken.FlagAndValue;

            case "--hold" when TryNumber(value, out double hold):
                options = options with { SwitchHoldSeconds = hold };
                return Taken.FlagAndValue;

            case "--switch-by-likeness":
                options = options with { SwitchesByLikeness = true };
                return Taken.Flag;

            case "--tempo-preferred" when TryNumber(value, out double preferred):
                options = options with { TempoPreferredBpm = preferred };
                return Taken.FlagAndValue;

            case "--tempo-width" when TryNumber(value, out double width):
                options = options with { TempoPreferenceWidth = width };
                return Taken.FlagAndValue;

            case "--tempo-onset" when TryNumber(value, out double onset):
                options = options with { TempoMinimumOnset = onset };
                return Taken.FlagAndValue;

            case "--tempo-clarity" when TryNumber(value, out double clarity):
                options = options with { TempoMinimumClarity = clarity };
                return Taken.FlagAndValue;

            case "--tempo-compression" when TryNumber(value, out double compression):
                options = options with { TempoCompression = compression };
                return Taken.FlagAndValue;

            case "--verbose" or "-v":
                options = options with { Verbose = true };
                return Taken.Flag;

            case "--out" when value is not null:
                options = options with { OutPath = value };
                return Taken.FlagAndValue;

            case "--compare" when value is not null:
                options = options with { ComparePath = value };
                return Taken.FlagAndValue;

            case "--threshold" when TryNumber(value, out double threshold):
                options = options with { FailThreshold = threshold };
                return Taken.FlagAndValue;

            case "--dump" when value is not null:
                options = options with { DumpPath = value };
                return Taken.FlagAndValue;

            case "--cache" when value is not null:
                options = options with { CachePath = value };
                return Taken.FlagAndValue;

            case "--local-keys" when value is not null:
                options = options with { LocalKeysPath = value };
                return Taken.FlagAndValue;

            case "--no-media-sessions":
                options = options with { MediaSessions = false };
                return Taken.Flag;

            case "--mic":
                options = options with { Microphone = true };
                return Taken.Flag;

            case "--mic-processing" when value is "raw" or "windows":
                options = options with { MicrophoneProcessing = value == "raw" ? MicrophoneProcessing.Raw : MicrophoneProcessing.Windows };
                return Taken.FlagAndValue;

            case "--levels":
                options = options with { Levels = true };
                return Taken.Flag;

            case "--as-microphone":
                options = options with { AsMicrophone = true };
                return Taken.Flag;

            case "--mic-gate" when TryNumber(value, out double gate):
                options = options with { MicrophoneGateDb = gate };
                return Taken.FlagAndValue;

            case "--mic-target" when TryNumber(value, out double target):
                options = options with { MicrophoneTargetDb = target };
                return Taken.FlagAndValue;

            case "--mic-floor" when value == "off":
                options = options with { MicrophoneFloorOff = true };
                return Taken.FlagAndValue;

            case "--mic-floor" when TryNumber(value, out double floor):
                options = options with { MicrophoneFloorDb = floor };
                return Taken.FlagAndValue;

            case "--mic-share" when TryNumber(value, out double share):
                options = options with { MicrophoneShare = share };
                return Taken.FlagAndValue;

            case "--mic-sustain" when TryNumber(value, out double sustain):
                options = options with { MicrophoneSustainSeconds = sustain };
                return Taken.FlagAndValue;

            case "--pool" when value is not null && value.Split('=') is [{ Length: > 0 } run, { Length: > 0 } baseline]:
                options = options with { PoolPairs = [.. options.PoolPairs, (run, baseline)] };
                return Taken.FlagAndValue;

            case "--help" or "-h":
                return Taken.Reject;

            default:
                return Taken.No;
        }
    }

    /// <summary>The flags of an evaluation (<c>--eval</c>).</summary>
    private static Taken Evaluation(string flag, string? value, ref CommandLineOptions options)
    {
        switch (flag)
        {
            case "--one-shot":
                options = options with { OneShot = true };
                return Taken.Flag;

            case "--key-only":
                options = options with { KeyOnly = true };
                return Taken.Flag;

            case "--score" when value is not null:
                options = options with { ScorePath = value };
                return Taken.FlagAndValue;

            case "--transitions":
                options = options with { Transitions = true };
                return Taken.Flag;

            case "--session":
                options = options with { Session = true };
                return Taken.Flag;

            case "--gaps" when GapPattern.TryParse(value, out GapPattern gaps):
                options = options with { Gaps = gaps };
                return Taken.FlagAndValue;

            case "--gap" when TryNumber(value, out double transitionGap) && transitionGap > 0:
                options = options with { TransitionGapSeconds = transitionGap };
                return Taken.FlagAndValue;

            case "--pairs" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pairs):
                options = options with { TransitionPairs = pairs };
                return Taken.FlagAndValue;

            case "--jobs" when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int jobs) && jobs >= 1:
                options = options with { Jobs = jobs };
                return Taken.FlagAndValue;

            case "--export-features" when value is not null:
                options = options with { ExportFeaturesPath = value };
                return Taken.FlagAndValue;

            case "--labels" when value is "tags" or "names":
                options = options with { LabelsFromTags = value is "tags" };
                return Taken.FlagAndValue;

            case "--with" when value is not null:
                options = options with
                {
                    Companions = [.. options.Companions, .. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                };
                return Taken.FlagAndValue;

            default:
                return Taken.No;
        }
    }

    /// <summary>The flags of the beat light's pulse (<c>--beats</c>).</summary>
    private static Taken Beats(string flag, string? value, ref CommandLineOptions options)
    {
        switch (flag)
        {
            case "--beats":
                options = options with { Beats = true };
                return Taken.Flag;

            case "--beats-out" when value is not null:
                options = options with { BeatsOutPath = value };
                return Taken.FlagAndValue;

            case "--pulse-dump" when value is not null:
                options = options with { PulseDumpPath = value };
                return Taken.FlagAndValue;

            default:
                return Taken.No;
        }
    }

    /// <summary>The flags that choose and weight the key detector.</summary>
    private static Taken KeyDetector(string flag, string? value, ref CommandLineOptions options)
    {
        switch (flag)
        {
            case "--key-detector" when value is "skey":
                options = options with { KeyDetector = KeyDetectorChoice.SKey };
                return Taken.FlagAndValue;

            case "--key-detector" when value is "fused":
                options = options with { KeyDetector = KeyDetectorChoice.Fused };
                return Taken.FlagAndValue;

            case "--fusion-weights" when value is not null
                && value.Split(',') is [var first, var second, .. var rest] && rest.Length <= 1
                && TryNumber(first, out double skeyWeight) && TryNumber(second, out double madmomWeight)
                && skeyWeight > 0 && madmomWeight > 0:
                double minorBias = 0;
                if (rest.Length == 1 && !TryNumber(rest[0], out minorBias))
                {
                    return Taken.Reject;
                }

                options = options with { FusionWeights = [skeyWeight, madmomWeight, minorBias] };
                return Taken.FlagAndValue;

            case "--key-detector" when value is "madmom":
                options = options with { KeyDetector = KeyDetectorChoice.Madmom };
                return Taken.FlagAndValue;

            case "--key-detector" when value is "chroma":
                options = options with { KeyDetector = KeyDetectorChoice.Chroma };
                return Taken.FlagAndValue;

            default:
                return Taken.No;
        }
    }

    private static bool TryChordBeats(string? text, out ChordBeatUse use)
    {
        use = text switch
        {
            "none" => ChordBeatUse.None,
            "snap" => ChordBeatUse.Snap,
            _ => (ChordBeatUse)(-1),
        };
        return Enum.IsDefined(use);
    }

    private static bool TryNumber(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
