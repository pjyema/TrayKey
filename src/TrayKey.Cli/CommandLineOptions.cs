// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.Core.Song;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Cli;

/// <summary>Arguments for the debugging harness. Hand-rolled to keep the dependency list at zero.</summary>
internal sealed record CommandLineOptions
{
    /// <summary>Analyse this audio file instead of live system audio.</summary>
    public string? FilePath { get; init; }

    /// <summary>Evaluate every labelled track in this folder (or listed in this manifest).</summary>
    public string? EvalPath { get; init; }

    /// <summary><c>--analyse &lt;file&gt;</c>: analyse this song whole (<c>SongAnalyzer</c>) and print what the analysis window would show.</summary>
    public string? AnalysePath { get; init; }

    /// <summary><c>--chords</c>: with <see cref="EvalPath"/>, score the chords of the whole-song analysis (against <c>audio | chords.lab</c>
    /// lines, or, with no reference, measure how steady they are) instead of keys.</summary>
    public bool Chords { get; init; }

    /// <summary><c>--lab &lt;file&gt;</c>: with <see cref="AnalysePath"/>, write the song's chords as a <c>.lab</c> file.</summary>
    public string? LabPath { get; init; }

    /// <summary><c>--chord-shift &lt;seconds&gt;</c>: moves every chord boundary (<see cref="ChordOptions.BoundaryShiftSeconds"/>); <c>null</c> keeps
    /// the default.</summary>
    public double? ChordShift { get; init; }

    /// <summary><c>--chord-shortest &lt;seconds&gt;</c>: the shortest chord kept (<see cref="ChordOptions.ShortestSeconds"/>).</summary>
    public double? ChordShortest { get; init; }

    /// <summary><c>--chord-fold &lt;seconds&gt;</c>: the longest stretch of a rare chord taken back into its relative or parallel neighbour
    /// (<see cref="ChordOptions.FoldRareSeconds"/>); 0 turns it off.</summary>
    public double? ChordFold { get; init; }

    /// <summary><c>--chord-fold-share &lt;share&gt;</c>: how small a share of the song the chord must be next to its neighbour's
    /// (<see cref="ChordOptions.FoldRareShare"/>).</summary>
    public double? ChordFoldShare { get; init; }

    /// <summary><c>--chord-pairs &lt;dominance&gt;</c>: how many times more of the song a mode must have for a chord split in two modes to join
    /// into it (<see cref="ChordOptions.ModePairDominance"/>); 0 turns it off.</summary>
    public double? ChordPairs { get; init; }

    /// <summary><c>--chord-fold-length &lt;share&gt;</c>: how long a folded chord may be next to its neighbour's stretch
    /// (<see cref="ChordOptions.FoldRareLength"/>).</summary>
    public double? ChordFoldLength { get; init; }

    /// <summary><c>--chord-beats none|snap</c>: how the beats decide where a chord changes (<see cref="ChordOptions.Beats"/>);
    /// <c>null</c> keeps the default.</summary>
    public ChordBeatUse? ChordBeats { get; init; }

    /// <summary><c>--chord-gain-db &lt;dB&gt;</c>: with <c>--eval --chords</c>, play every file this much louder (negative: quieter) before the
    /// analysis, to measure how much the chord score depends on level.</summary>
    public double? ChordGainDb { get; init; }

    /// <summary><c>--chord-detune-cents &lt;c&gt;</c>: with <c>--eval --chords</c>, play every file this many cents higher (negative: lower), to
    /// measure how much the chord score depends on tuning.</summary>
    public double? ChordDetuneCents { get; init; }

    /// <summary><c>--json</c>: with <see cref="AnalysePath"/>, write the report as JSON (without the waveform and the notes).</summary>
    public bool Json { get; init; }

    /// <summary><c>--sections-eval &lt;manifest&gt;</c>: a research mode that replays each track as a session plays it and counts the key
    /// changes the whole-song analysis finds in it.</summary>
    public string? SectionsEvalPath { get; init; }

    /// <summary><c>--splices &lt;n&gt;</c>: with <see cref="SectionsEvalPath"/>, also cut this many pairs of tracks in unrelated keys together
    /// and measure how soon the analysis finds the change.</summary>
    public int Splices { get; init; }

    /// <summary>Length of audio handed to the detector. 15 s matches S-KEY's training excerpts.</summary>
    public double WindowSeconds { get; init; } = 15.0;

    public double IntervalSeconds { get; init; } = 5.0;

    /// <summary>Stop live capture after this many seconds. Zero means run until Ctrl+C.</summary>
    public double DurationSeconds { get; init; }

    public double? MemorySeconds { get; init; }

    public double? SwitchMargin { get; init; }

    public double? SettledEvidenceSeconds { get; init; }

    public double? SwitchHoldSeconds { get; init; }

    /// <summary><c>--switch-by-likeness</c>: <see cref="KeyTrackerOptions.SwitchesByLikeness"/>, to measure it.</summary>
    public bool SwitchesByLikeness { get; init; }

    public double? TempoPreferredBpm { get; init; }

    public double? TempoPreferenceWidth { get; init; }

    public double? TempoMinimumOnset { get; init; }

    public double? TempoMinimumClarity { get; init; }

    public double? TempoCompression { get; init; }

    public bool Verbose { get; init; }

    public string? OutPath { get; init; }

    public string? ComparePath { get; init; }

    /// <summary>With <see cref="ComparePath"/>, fail when mean MIREX drops by more than this.</summary>
    public double FailThreshold { get; init; } = 0.02;

    /// <summary>With <see cref="FilePath"/> or <see cref="EvalPath"/>, dump every DSP stage here.</summary>
    public string? DumpPath { get; init; }

    /// <summary>With <see cref="FilePath"/> or <see cref="EvalPath"/>, keep S-KEY's answers in this directory and reuse them.</summary>
    public string? CachePath { get; init; }

    /// <summary>With <see cref="EvalPath"/>, a folder of local-key timelines, one csv named for each track: each track is also scored
    /// against the key of the moment.</summary>
    public string? LocalKeysPath { get; init; }

    /// <summary>With <see cref="EvalPath"/>, skip tempo and the chroma comparison: key smoothing sweeps need neither.</summary>
    public bool KeyOnly { get; init; }

    /// <summary>With <see cref="EvalPath"/>, give the detector each whole track in one call instead of replaying it.</summary>
    public bool OneShot { get; init; }

    public KeyDetectorChoice KeyDetector { get; init; } = KeyDetectorChoice.Auto;

    /// <summary>With <see cref="EvalPath"/>, score another tool's key predictions from this file instead of running a detector.</summary>
    public string? ScorePath { get; init; }

    /// <summary>Without <see cref="EvalPath"/>, the beat light's pulse now, live or from <see cref="FilePath"/>. With it, the manifest is
    /// of beat-annotated tracks (<c>audio | beats</c>) and the run is a beat evaluation: the pulse replayed over each track and scored,
    /// or, with <see cref="ScorePath"/>, another tool's beat files scored.</summary>
    public bool Beats { get; init; }

    /// <summary>With <see cref="Beats"/> and <see cref="FilePath"/>: write the beats the light was told of as a <c>.beats</c> file. With
    /// <see cref="EvalPath"/>, a folder: <c>told/</c> and <c>expected/</c>, one such file for each track.</summary>
    public string? BeatsOutPath { get; init; }

    /// <summary>With <see cref="Beats"/> and <see cref="FilePath"/>: write the pulse's state at each frame of the panel, as CSV.</summary>
    public string? PulseDumpPath { get; init; }

    /// <summary>With <see cref="EvalPath"/>, also splice tracks back to back and measure how the display copes.</summary>
    public bool Transitions { get; init; }

    /// <summary>Live mode: follow Windows' media sessions, so a new track starts a new analysis. On by default, as in the tray;
    /// <c>--no-media-sessions</c> shows what the audio alone does.</summary>
    public bool MediaSessions { get; init; } = true;

    /// <summary><c>--mic</c>: listen live to Windows' default microphone instead of the PC's sound. A media session says nothing of the room, so
    /// they are not followed.</summary>
    public bool Microphone { get; init; }

    /// <summary><c>--mic-processing raw|windows</c>: with <see cref="Microphone"/>, the device's own signal (when it offers it) or Windows'
    /// processing of it; <c>null</c> when the flag was not given, which means raw.</summary>
    public MicrophoneProcessing? MicrophoneProcessing { get; init; }

    /// <summary><c>--levels</c>: with <see cref="Microphone"/>, one line a second of how loud the microphone is.</summary>
    public bool Levels { get; init; }

    /// <summary><c>--as-microphone</c>: with <c>--file</c> or <c>--eval</c>, play every track through the stage a microphone's audio goes
    /// through (<see cref="MicrophoneLevel"/>) before it is analysed, to measure what the stage costs and gains before anyone hears it.</summary>
    public bool AsMicrophone { get; init; }

    /// <summary><c>--mic-gate &lt;dBFS&gt;</c>: the stage's gate, for this run only (the app's is <see cref="MicrophoneLevelOptions.GateDb"/>).
    /// </summary>
    public double? MicrophoneGateDb { get; init; }

    /// <summary><c>--mic-target &lt;dBFS&gt;</c>: the level the stage brings sound to, for this run only.</summary>
    public double? MicrophoneTargetDb { get; init; }

    /// <summary><c>--mic-floor &lt;dB&gt;</c>: how far above the room's own sound a frequency must stand, for this run only.</summary>
    public double? MicrophoneFloorDb { get; init; }

    /// <summary><c>--mic-floor off</c>: no room's floor, the stage's gate alone, to measure what the floor does.</summary>
    public bool MicrophoneFloorOff { get; init; }

    /// <summary><c>--mic-share &lt;share&gt;</c>: the share of the band above the floor that makes sound, from 0 to 1, for this run only.</summary>
    public double? MicrophoneShare { get; init; }

    /// <summary><c>--mic-sustain &lt;seconds&gt;</c>: how long sound must last before it is music, 0 for no wait, for this run only.</summary>
    public double? MicrophoneSustainSeconds { get; init; }

    /// <summary>The stage's constants with this run's overrides, when the audio goes through it (<c>--mic</c> or <c>--as-microphone</c>).</summary>
    public MicrophoneLevelOptions StageOptions => new()
    {
        GateDb = MicrophoneGateDb ?? new MicrophoneLevelOptions().GateDb,
        TargetDb = MicrophoneTargetDb ?? new MicrophoneLevelOptions().TargetDb,
        AboveFloorDb = MicrophoneFloorDb ?? new MicrophoneLevelOptions().AboveFloorDb,
        RoomFloorEnabled = !MicrophoneFloorOff,
        MusicShare = MicrophoneShare ?? new MicrophoneLevelOptions().MusicShare,
        SustainSeconds = MicrophoneSustainSeconds ?? new MicrophoneLevelOptions().SustainSeconds,
    };

    /// <summary>What to give a replay: the stage's options with <c>--as-microphone</c>, nothing without it.</summary>
    public MicrophoneLevelOptions? ReplayStage => AsMicrophone ? StageOptions : null;

    /// <summary>With <see cref="Transitions"/>, how many pairs of tracks to splice.</summary>
    public int TransitionPairs { get; init; } = 24;

    /// <summary>With <see cref="EvalPath"/>, play every track with silence inserted into it, the way a slow piece with long rests sounds:
    /// the score's distance from the ungapped run is what silence costs.</summary>
    public GapPattern? Gaps { get; init; }

    /// <summary>With <see cref="EvalPath"/>, replay as if a media session were playing each track from its first sample, as the tray
    /// usually runs: a silence is a rest in the track, not the end of it. With <see cref="Transitions"/> it applies to the replays where
    /// the new track is announced.</summary>
    public bool Session { get; init; }

    /// <summary>With <see cref="Transitions"/>, seconds of digital silence between the two spliced tracks, as a player that pauses between
    /// songs makes; zero splices them back to back, and the crossfade runs too.</summary>
    public double TransitionGapSeconds { get; init; }

    /// <summary>With <see cref="EvalPath"/>, how many tracks to analyse at once. Each worker has its own detectors (they keep scratch
    /// buffers between calls); the report lists the tracks in manifest order whatever the number.</summary>
    public int Jobs { get; init; } = 1;

    /// <summary><c>--pool run.json=baseline.json</c>, repeatable: compare several finished runs against their baselines at once, with one
    /// interval over all of them. Reads no audio and runs no detector.</summary>
    public IReadOnlyList<(string Run, string Baseline)> PoolPairs { get; init; } = [];

    /// <summary><c>--export-features &lt;file.jsonl&gt;</c>: with <see cref="EvalPath"/>, one JSON line per key analysis, in manifest
    /// order: the track, when, the truth, every model's 24 scores, and the window's chroma, bass chroma and tuning. What
    /// <c>tools/research/</c> fits on.</summary>
    public string? ExportFeaturesPath { get; init; }

    /// <summary><c>--labels tags</c>: with a folder for <see cref="EvalPath"/>, take each file's key from its "initial key" tag instead of
    /// its name. Not truth: a measure of agreement with the tool that tagged it.</summary>
    public bool LabelsFromTags { get; init; }

    /// <summary><c>--with madmom</c> (or <c>skey</c>): with <see cref="ExportFeaturesPath"/>, run these models on every window the key
    /// detector analyses and record their scores beside its own, for fitting a fusion. They change nothing the run measures.</summary>
    public IReadOnlyList<string> Companions { get; init; } = [];

    /// <summary><c>--fusion-weights s,m[,minor]</c>: with <c>--key-detector fused</c>, S-KEY's and madmom's weights in the sum of
    /// log-probabilities, and a bias added to the minor keys. The default is what the tray runs (<see cref="FusedKeyDetector.Default"/>);
    /// 1,1,0 is the plain product.</summary>
    public IReadOnlyList<double> FusionWeights { get; init; } =
        [FusedKeyDetector.DefaultSKeyWeight, FusedKeyDetector.DefaultMadmomWeight, FusedKeyDetector.DefaultMinorBias];

    public TempoDetectorOptions ToTempoOptions()
    {
        var defaults = new TempoDetectorOptions();
        return new TempoDetectorOptions
        {
            PreferredBpm = TempoPreferredBpm ?? defaults.PreferredBpm,
            PreferenceWidthOctaves = TempoPreferenceWidth ?? defaults.PreferenceWidthOctaves,
            MinimumOnsetStrength = TempoMinimumOnset ?? defaults.MinimumOnsetStrength,
            MinimumPulseClarity = TempoMinimumClarity ?? defaults.MinimumPulseClarity,
            Compression = TempoCompression ?? defaults.Compression,
        };
    }

    /// <summary>The settings that change what an evaluation measures, as the flags that set them, or "defaults": the report keeps them,
    /// and <c>--compare</c> warns when a run and its baseline differ in them. <c>--key-only</c> is one: with no tempo detector nothing
    /// asks for an analysis when the tempo becomes ready, so borderline tracks settle elsewhere.</summary>
    public string EvalSettings
    {
        get
        {
            var defaults = new CommandLineOptions();
            var flags = new List<string>();
            void Add(bool set, FormattableString flag)
            {
                if (set)
                {
                    flags.Add(flag.ToString(CultureInfo.InvariantCulture));
                }
            }

            Add(KeyDetector == KeyDetectorChoice.Chroma, $"--key-detector chroma");
            Add(KeyDetector == KeyDetectorChoice.Madmom, $"--key-detector madmom");
            Add(KeyDetector == KeyDetectorChoice.Fused, $"--key-detector fused");
            Add(KeyDetector == KeyDetectorChoice.Fused && !FusionWeights.SequenceEqual(defaults.FusionWeights),
                $"--fusion-weights {string.Join(',', FusionWeights.Select(w => w.ToString(CultureInfo.InvariantCulture)))}");
            Add(OneShot, $"--one-shot");
            Add(KeyOnly, $"--key-only");
            Add(WindowSeconds != defaults.WindowSeconds, $"--window {WindowSeconds}");
            Add(IntervalSeconds != defaults.IntervalSeconds, $"--interval {IntervalSeconds}");
            Add(MemorySeconds is not null, $"--memory {MemorySeconds}");
            Add(SwitchMargin is not null, $"--margin {SwitchMargin}");
            Add(SettledEvidenceSeconds is not null, $"--settle {SettledEvidenceSeconds}");
            Add(SwitchHoldSeconds is not null, $"--hold {SwitchHoldSeconds}");
            Add(SwitchesByLikeness, $"--switch-by-likeness");
            Add(TempoPreferredBpm is not null, $"--tempo-preferred {TempoPreferredBpm}");
            Add(TempoPreferenceWidth is not null, $"--tempo-width {TempoPreferenceWidth}");
            Add(TempoMinimumOnset is not null, $"--tempo-onset {TempoMinimumOnset}");
            Add(TempoMinimumClarity is not null, $"--tempo-clarity {TempoMinimumClarity}");
            Add(TempoCompression is not null, $"--tempo-compression {TempoCompression}");
            Add(Gaps is not null, $"--gaps {Gaps}");
            Add(Session, $"--session");
            Add(AsMicrophone, $"--as-microphone");
            Add(AsMicrophone && MicrophoneGateDb is not null, $"--mic-gate {MicrophoneGateDb}");
            Add(AsMicrophone && MicrophoneTargetDb is not null, $"--mic-target {MicrophoneTargetDb}");
            Add(AsMicrophone && MicrophoneFloorOff, $"--mic-floor off");
            Add(AsMicrophone && MicrophoneFloorDb is not null, $"--mic-floor {MicrophoneFloorDb}");
            Add(AsMicrophone && MicrophoneShare is not null, $"--mic-share {MicrophoneShare}");
            Add(AsMicrophone && MicrophoneSustainSeconds is not null, $"--mic-sustain {MicrophoneSustainSeconds}");
            return flags.Count == 0 ? "defaults" : string.Join(' ', flags);
        }
    }

    /// <summary>What the replayed media session says about the audio: <see cref="TrackContinuity.Playing"/> with <c>--session</c>.</summary>
    public TrackContinuity ReplayContinuity => Session ? TrackContinuity.Playing : TrackContinuity.None;

    /// <summary>The chord options the flags give: today's values for each flag not set.</summary>
    public ChordOptions ToChordOptions() => new(
        ChordShift ?? ChordOptions.Default.BoundaryShiftSeconds,
        ChordShortest ?? ChordOptions.Default.ShortestSeconds,
        ChordBeats ?? ChordOptions.Default.Beats,
        ChordFold ?? ChordOptions.Default.FoldRareSeconds,
        ChordFoldShare ?? ChordOptions.Default.FoldRareShare,
        ChordPairs ?? ChordOptions.Default.ModePairDominance,
        ChordFoldLength ?? ChordOptions.Default.FoldRareLength);

    /// <summary>The chord flags that changed what the run measured, in words; empty when none did.</summary>
    public string ChordSettings
    {
        get
        {
            List<string> parts = [];
            if (ChordShift is { } shift)
            {
                parts.Add(Invariant.Format($"--chord-shift {shift}"));
            }

            if (ChordShortest is { } shortest)
            {
                parts.Add(Invariant.Format($"--chord-shortest {shortest}"));
            }

            if (ChordBeats is { } beats)
            {
                parts.Add($"--chord-beats {(beats == ChordBeatUse.Snap ? "snap" : "none")}");
            }

            if (ChordFold is { } fold)
            {
                parts.Add(Invariant.Format($"--chord-fold {fold}"));
            }

            if (ChordFoldShare is { } foldShare)
            {
                parts.Add(Invariant.Format($"--chord-fold-share {foldShare}"));
            }

            if (ChordFoldLength is { } foldLength)
            {
                parts.Add(Invariant.Format($"--chord-fold-length {foldLength}"));
            }

            if (ChordPairs is { } pairs)
            {
                parts.Add(Invariant.Format($"--chord-pairs {pairs}"));
            }

            if (ChordGainDb is { } gain)
            {
                parts.Add(Invariant.Format($"--chord-gain-db {gain}"));
            }

            if (ChordDetuneCents is { } detune)
            {
                parts.Add(Invariant.Format($"--chord-detune-cents {detune}"));
            }

            return string.Join(' ', parts);
        }
    }

    public LiveAnalyzerOptions ToAnalyzerOptions()
    {
        var tracker = new KeyTrackerOptions { SwitchesByLikeness = SwitchesByLikeness };
        if (MemorySeconds is { } memory)
        {
            tracker = tracker with { MemorySeconds = memory };
        }

        if (SwitchMargin is { } margin)
        {
            tracker = tracker with { SwitchMargin = margin };
        }

        if (SettledEvidenceSeconds is { } settled)
        {
            tracker = tracker with { SettledEvidenceSeconds = settled };
        }

        if (SwitchHoldSeconds is { } hold)
        {
            tracker = tracker with { SwitchHoldSeconds = hold };
        }

        return new LiveAnalyzerOptions
        {
            IntervalSeconds = IntervalSeconds,
            WarmUpIntervalSeconds = Math.Min(IntervalSeconds, new LiveAnalyzerOptions().WarmUpIntervalSeconds),
            Key = tracker,
        };
    }

    /// <summary>Returns null when the arguments are unusable.</summary>
    public static CommandLineOptions? Parse(string[] args) => CommandLineParser.Parse(args);
}
