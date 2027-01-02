// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Cli;

/// <summary>Whether the flags that were read can be used together, and if not, why: the checks run in a fixed order, a group of related
/// ones at a time, and the first to fail speaks.</summary>
internal static class CommandLineValidation
{
    /// <summary>The first thing wrong with <paramref name="options"/>, in words, or <c>null</c> when they can be used.</summary>
    public static string? Problem(CommandLineOptions options) =>
        Shared(options) ?? Microphone(options) ?? Beats(options) ?? Chords(options) ?? WholeSong(options) ?? Replays(options) ?? KeyDetector(options)
        ?? Pool(options);

    /// <summary>Values every mode reads: the windows, the smoothing, the tempo detector, one audio source.</summary>
    private static string? Shared(CommandLineOptions options)
    {
        if (options.WindowSeconds <= 0 || options.IntervalSeconds <= 0
            || options.MemorySeconds <= 0 || options.SettledEvidenceSeconds < 0)
        {
            return "--window, --interval and --memory must be positive; --settle must not be negative.";
        }

        if (options.FilePath is not null && options.EvalPath is not null)
        {
            return "Use either --file or --eval, not both.";
        }

        if (options.TempoPreferredBpm <= 0 || options.TempoPreferenceWidth <= 0 || options.TempoMinimumOnset < 0
            || options.TempoMinimumClarity < 0 || options.TempoCompression <= 0)
        {
            return "--tempo-preferred, --tempo-width and --tempo-compression must be positive; --tempo-onset and --tempo-clarity must not be " +
                "negative.";
        }

        if (options.FailThreshold < 0)
        {
            return "--threshold must not be negative.";
        }

        return null;
    }

    /// <summary>The flags of <c>--mic</c>, which listens to the room now: no file, no evaluation, no pulse, and the flags that only mean something
    /// with it.</summary>
    private static string? Microphone(CommandLineOptions options)
    {
        if (options.Microphone && (options.FilePath is not null || options.EvalPath is not null))
        {
            return "--mic listens to the microphone now: it cannot be combined with --file or --eval.";
        }

        if (options.Microphone && options.Beats)
        {
            return "--beats listens to the PC's sound only: it cannot be combined with --mic.";
        }

        if (!options.Microphone && (options.Levels || options.MicrophoneProcessing is not null))
        {
            return "--levels and --mic-processing belong to --mic.";
        }

        if (options.AsMicrophone && options.FilePath is null && options.EvalPath is null)
        {
            return "--as-microphone plays files through the microphone's stage: it needs --file or --eval (--mic listens to the real one).";
        }

        if (options.AsMicrophone && options.Microphone)
        {
            return "--as-microphone is for files; with --mic the audio is the microphone's own.";
        }

        if ((options.MicrophoneGateDb is not null || options.MicrophoneTargetDb is not null) && !options.Microphone && !options.AsMicrophone)
        {
            return "--mic-gate and --mic-target set the microphone stage's constants: they need --mic or --as-microphone.";
        }

        if (options.MicrophoneGateDb is > 0 || options.MicrophoneTargetDb is > 0)
        {
            return "--mic-gate and --mic-target are levels in dBFS, so at most 0.";
        }

        if ((options.MicrophoneFloorDb is not null || options.MicrophoneFloorOff || options.MicrophoneShare is not null
                || options.MicrophoneSustainSeconds is not null)
            && !options.Microphone && !options.AsMicrophone)
        {
            return "--mic-floor, --mic-share and --mic-sustain set the microphone stage's room check: they need --mic or --as-microphone.";
        }

        if (options.MicrophoneFloorDb is < 0 || options.MicrophoneShare is <= 0 or > 1 || options.MicrophoneSustainSeconds is < 0)
        {
            return "--mic-floor is a number of dB, at least 0 (or off), --mic-share a share above 0 and at most 1, "
                + "and --mic-sustain a time in seconds, at least 0.";
        }

        return null;
    }

    /// <summary>The flags of <c>--beats</c>, which belong to a pulse now or to a beat evaluation, never both.</summary>
    private static string? Beats(CommandLineOptions options)
    {
        if (options.Beats && options.EvalPath is null && (options.ScorePath is not null || options.OutPath is not null
            || options.ComparePath is not null || options.Jobs > 1))
        {
            return "--beats without --eval is the pulse now: --score, --out, --compare and --jobs belong to the evaluation.";
        }

        if (!options.Beats && (options.BeatsOutPath is not null || options.PulseDumpPath is not null))
        {
            return "--beats-out and --pulse-dump belong to --beats.";
        }

        if (options.PulseDumpPath is not null && options.FilePath is null)
        {
            return "--pulse-dump needs --file.";
        }

        if (options.Beats && options.ScorePath is not null && options.BeatsOutPath is not null)
        {
            return "--beats-out writes what a replay told of; --score reads another tool's files and tells of nothing.";
        }

        if (ScoresAnnotationFiles(options)
            && (options.Transitions || options.OneShot || options.Session || options.KeyOnly || options.DumpPath is not null
                || options.ExportFeaturesPath is not null || options.LabelsFromTags || (options.ComparePath is not null && !ReplaysBeats(options))))
        {
            return "--beats scores files against a manifest; it cannot be combined with the key evaluation's options (and --compare is for a " +
                "beat replay).";
        }

        return null;
    }

    /// <summary>The flags of <c>--chords</c>, which scores a manifest's chords, and of <c>--lab</c>, which writes one song's.</summary>
    private static string? Chords(CommandLineOptions options)
    {
        if (options.Chords && (options.EvalPath is null || options.Beats || options.ScorePath is not null || options.Transitions || options.OneShot
            || options.Session || options.KeyOnly || options.DumpPath is not null || options.ExportFeaturesPath is not null
            || options.LabelsFromTags || options.Gaps is not null))
        {
            return "--chords needs --eval and scores the whole-song analysis's chords: it cannot be combined with --beats, --score, " +
                "--transitions, --one-shot, --session, --key-only, --dump, --export-features, --labels or --gaps.";
        }

        if (options.LabPath is not null && options.AnalysePath is null)
        {
            return "--lab belongs to --analyse.";
        }

        if ((options.ChordShift is not null || options.ChordShortest is not null || options.ChordBeats is not null
                || options.ChordFold is not null || options.ChordFoldShare is not null || options.ChordFoldLength is not null
                || options.ChordPairs is not null)
            && options.AnalysePath is null && !options.Chords)
        {
            return "--chord-shift, --chord-shortest, --chord-beats, --chord-fold, --chord-fold-share, --chord-fold-length " +
                "and --chord-pairs belong to --analyse and to --eval with --chords.";
        }

        if (options.MadmomChords && options.AnalysePath is null && !options.Chords && options.SectionsEvalPath is null)
        {
            return "--chord-model belongs to --analyse, to --eval with --chords and to --sections-eval.";
        }

        if (options.ChordShortest is < 0 || options.ChordFold is < 0 || options.ChordFoldShare is < 0 || options.ChordFoldLength is < 0
            || options.ChordPairs is < 0)
        {
            return "--chord-shortest, --chord-fold, --chord-fold-share, --chord-fold-length and --chord-pairs cannot be negative.";
        }

        if ((options.ChordGainDb is not null || options.ChordDetuneCents is not null) && !(options.EvalPath is not null && options.Chords))
        {
            return "--chord-gain-db and --chord-detune-cents belong to --eval with --chords.";
        }

        if (options.ChordGainDb is { } gain && !double.IsFinite(gain))
        {
            return "--chord-gain-db must be a number.";
        }

        if (options.ChordDetuneCents is { } cents && !(Math.Abs(cents) <= 600))
        {
            return "--chord-detune-cents must be between -600 and 600.";
        }

        return null;
    }

    /// <summary>The flags of <c>--file</c> and <c>--eval</c>: what a replay or an evaluation can be combined with.</summary>
    private static string? Replays(CommandLineOptions options)
    {
        if (options.EvalPath is null && (options.OutPath is not null || options.ComparePath is not null))
        {
            return "--out and --compare require --eval.";
        }

        if (options.DumpPath is not null && options.FilePath is null && options.EvalPath is null)
        {
            return "--dump requires --file or --eval.";
        }

        if (options.LocalKeysPath is not null && (options.EvalPath is null || options.ScorePath is not null || options.Chords || options.Beats))
        {
            return "--local-keys needs --eval of keys, with a detector to run, so not --score, --chords or --beats.";
        }

        if (options.CachePath is not null
            && ((options.EvalPath is null && options.FilePath is null && !IsWholeSong(options)) || options.ScorePath is not null
                || options.KeyDetector == KeyDetectorChoice.Chroma || options.Beats))
        {
            return "--cache needs --eval, --file, --analyse or --sections-eval with the S-KEY detector; the chroma detector is cheap to recompute, " +
                "--score runs no " +
                "detector, and --beats has its own model.";
        }

        if (options.KeyOnly && options.EvalPath is null)
        {
            return "--key-only requires --eval.";
        }

        if (options.OneShot && (options.EvalPath is null || options.Transitions || options.ScorePath is not null || options.DumpPath is not null))
        {
            return "--one-shot requires --eval, and replays nothing, so it cannot be combined with --transitions, --score or --dump.";
        }

        if ((options.ScorePath is not null || options.Transitions) && options.EvalPath is null)
        {
            return "--score and --transitions require --eval.";
        }

        if (options.ScorePath is not null && (options.Transitions || options.DumpPath is not null))
        {
            return "--score reads another tool's predictions, so it has no audio to splice or dump.";
        }

        if (options.TransitionPairs < 1)
        {
            return "--pairs must be at least 1.";
        }

        if (options.Gaps is not null
            && (options.EvalPath is null || options.OneShot || options.ScorePath is not null || options.Transitions))
        {
            return "--gaps needs --eval and replays every track with silence in it, so it cannot be combined with --one-shot, --score or " +
                "--transitions (--gap sets the silence between spliced tracks).";
        }

        if (options.Session && ((options.EvalPath is null && options.FilePath is null) || options.ScorePath is not null || options.OneShot))
        {
            return "--session needs --eval or --file and replays the audio, so it cannot be combined with --score or --one-shot.";
        }

        if (options.TransitionGapSeconds > 0 && !options.Transitions)
        {
            return "--gap requires --transitions.";
        }

        if (options.Jobs > 1 && ((options.EvalPath is null && options.SectionsEvalPath is null) || options.ScorePath is not null
            || options.DumpPath is not null))
        {
            return "--jobs needs --eval (or --sections-eval) and a detector to run, so it cannot be combined with --score; nor with --dump, " +
                "whose files one track " +
                "at a time can be read.";
        }

        if ((options.ExportFeaturesPath is not null || options.LabelsFromTags) && (options.EvalPath is null || options.ScorePath is not null))
        {
            return "--export-features and --labels need --eval, and a detector to run, so not --score.";
        }

        return null;
    }

    /// <summary>The flags of the whole-song modes: <c>--analyse</c> takes one file, <c>--sections-eval</c> a manifest, and neither takes another
    /// source or a mode of its own.</summary>
    private static string? WholeSong(CommandLineOptions options)
    {
        if (options.AnalysePath is not null && options.SectionsEvalPath is not null)
        {
            return "Use either --analyse or --sections-eval, not both.";
        }

        if (IsWholeSong(options)
            && (options.FilePath is not null || options.EvalPath is not null || options.Microphone || options.Beats
                || options.ScorePath is not null || options.PoolPairs.Count > 0))
        {
            return "--analyse and --sections-eval read whole songs on their own: they cannot be combined with --file, --eval, --mic, --beats, " +
                "--score or --pool.";
        }

        if (options.Json && options.AnalysePath is null)
        {
            return "--json belongs to --analyse.";
        }

        if (options.Splices < 0 || (options.Splices > 0 && options.SectionsEvalPath is null))
        {
            return "--splices is a number of pairs, at least 1, and belongs to --sections-eval.";
        }

        return null;
    }

    private static bool IsWholeSong(CommandLineOptions options) => options.AnalysePath is not null || options.SectionsEvalPath is not null;

    /// <summary>The flags that choose and weight the key detector.</summary>
    private static string? KeyDetector(CommandLineOptions options)
    {
        if (!options.FusionWeights.SequenceEqual(new CommandLineOptions().FusionWeights) && options.KeyDetector != KeyDetectorChoice.Fused)
        {
            return "--fusion-weights needs --key-detector fused.";
        }

        if (options.Companions.Count > 0)
        {
            string primary = options.KeyDetector == KeyDetectorChoice.Madmom ? "madmom" : "skey";
            if (options.KeyDetector is not (KeyDetectorChoice.SKey or KeyDetectorChoice.Madmom))
            {
                return "--with adds a model beside one key detector: give --key-detector skey or madmom.";
            }

            if (options.ExportFeaturesPath is null
                || options.Companions.Any(c => c is not ("skey" or "madmom") || c == primary)
                || options.Companions.Distinct().Count() != options.Companions.Count)
            {
                return "--with takes skey or madmom, each once and not the key detector itself, and needs --export-features.";
            }
        }

        return null;
    }

    /// <summary><c>--pool</c> runs nothing, so it takes no other mode.</summary>
    private static string? Pool(CommandLineOptions options)
    {
        if (options.PoolPairs.Count > 0
            && (options.EvalPath is not null || options.FilePath is not null || options.ComparePath is not null || options.OutPath is not null))
        {
            return "--pool compares finished runs (run.json=baseline.json, repeated); it runs nothing, so it takes no other mode.";
        }

        return null;
    }

    /// <summary>A run that scores beats against a manifest instead of keys and tempo.</summary>
    private static bool ScoresAnnotationFiles(CommandLineOptions options) => options.Beats && options.EvalPath is not null;

    /// <summary>A beat evaluation that replays the pulse over each track, as against one that reads another tool's files.</summary>
    private static bool ReplaysBeats(CommandLineOptions options) => options.Beats && options.EvalPath is not null && options.ScorePath is null;
}
