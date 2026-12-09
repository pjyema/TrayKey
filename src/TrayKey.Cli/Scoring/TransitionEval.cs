// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using TrayKey.Audio;
using TrayKey.Cli.Reports;
using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary><c>--transitions</c>: splices labelled tracks back to back, with no silence between them (or, with <c>--gap</c>, with a
/// pause), and measures how the display copes with the change.</summary>
/// <remarks>
/// <para>This is the case a DJ, a gapless album or an autoplay queue produces, and the one <see cref="ListeningBuffer"/> cannot see: it
/// starts a new segment only on a gap or a second of silence, so two songs blend until the old evidence has decayed. Each pair is spliced
/// twice, as a hard cut and as a crossfade, and scored by <see cref="TransitionScoring"/>. With <c>--gap</c> the pairs are spliced once,
/// with that much silence between them, as a player that pauses between songs does: the case the silence rule exists for.</para>
/// <para>Each splice is then replayed once more with a media session announcing the new track at the change, as the app does with any
/// player that has one (<see cref="TrackFollower"/>), counting the first key shown, provisional or settled.</para>
/// <para>Only the first minute of each track is used, and only if that minute settles on its true key when played alone, so a slow or
/// wrong result belongs to the transition, not to the detector.</para>
/// </remarks>
[SupportedOSPlatform("windows6.1")]
internal static class TransitionEval
{
    private const double SideSeconds = 60;
    private const double CrossfadeSeconds = 6;

    /// <summary>The fade at the edges of a gap, as in <see cref="AudioSplice.InsertSilences"/>.</summary>
    private const double GapFadeSeconds = 0.02;

    internal sealed record Candidate(string Name, string Path, MusicalKey Key);

    public static TransitionSummary? Run(IReadOnlyList<Candidate> candidates, IKeyDetector keyDetector, CommandLineOptions options)
    {
        LiveAnalyzerOptions analyzerOptions = options.ToAnalyzerOptions();
        int rate = keyDetector.RequiredSampleRate;
        int side = (int)(SideSeconds * rate);
        int crossfade = (int)(CrossfadeSeconds * rate);
        int gap = (int)(options.TransitionGapSeconds * rate);
        var audio = new Dictionary<string, float[]>();
        var rightAlone = new Dictionary<string, bool>();

        // The candidates settled on their true key over their whole length, but only the first minute is spliced, and the two can
        // disagree: each track about to be used must settle on its true key over that minute alone; the ones that do not are dropped and
        // pairs chosen again.
        List<Candidate> pool = [.. candidates];
        IReadOnlyList<(int First, int Second)> pairs;
        while (true)
        {
            pairs = TransitionPairing.Choose([.. pool.Select(c => (c.Name, c.Key))], options.TransitionPairs);
            List<Candidate> failed =
            [
                .. pairs
                    .SelectMany(p => new[] { p.First, p.Second })
                    .Distinct()
                    .Select(index => pool[index])
                    .Where(c => !GetsRightAlone(
                        c, rate, side, keyDetector, options.WindowSeconds, analyzerOptions, options.ReplayStage, audio, rightAlone)),
            ];
            if (failed.Count == 0)
            {
                break;
            }

            pool = [.. pool.Except(failed)];
        }

        Console.WriteLine();
        if (pairs.Count == 0)
        {
            Console.WriteLine("Transitions - skipped: fewer than two tracks with different keys that the detector gets right on its own.");
            return null;
        }

        Console.WriteLine(
            Invariant.Format($"Transitions - {pairs.Count} pair(s) spliced back to back ") +
            Invariant.Format($"{(gap > 0 ? $"with {options.TransitionGapSeconds:0.##} s of silence between them" : "with no silence")}, first ") +
            Invariant.Format($"{SideSeconds:F0} s of each track."));
        Console.WriteLine("  Each track's first minute settles on its true key when played alone, so a slow or wrong result is the transition's.");
        Console.WriteLine(gap > 0
            ? $"  {"From -> to",-26} {"With the gap",-34} {"Announced",-24} Tracks"
            : $"  {"From -> to",-26} {"Hard cut",-34} {"6 s crossfade",-34} {"Announced (cut, fade)",-24} Tracks");

        var items = new List<TransitionItem>();

        foreach ((int firstIndex, int secondIndex) in pairs)
        {
            Candidate from = pool[firstIndex], to = pool[secondIndex];
            float[] a, b;
            try
            {
                a = Load(from.Path, rate, side, audio);
                b = Load(to.Path, rate, side, audio);
            }
            catch (Exception exception)
            {
                Console.WriteLine($"  {from.Name} -> {to.Name}: unreadable: {exception.Message}");
                continue;
            }

            // A pause between the tracks and a crossfade do not go together: with a gap only the cut is run.
            TransitionOutcome cut = Splice(
                a, b, 0, gap, rate, keyDetector, options.WindowSeconds, analyzerOptions, options.ReplayStage, to.Key, announced: false,
                options.ReplayContinuity);
            TransitionOutcome? fade = gap > 0 ? null
                : Splice(
                    a, b, crossfade, 0, rate, keyDetector, options.WindowSeconds, analyzerOptions, options.ReplayStage, to.Key, announced: false,
                    options.ReplayContinuity);
            TransitionOutcome announcedCut = Splice(
                a, b, 0, gap, rate, keyDetector, options.WindowSeconds, analyzerOptions, options.ReplayStage, to.Key, announced: true,
                options.ReplayContinuity);
            TransitionOutcome? announcedFade = gap > 0 ? null
                : Splice(
                    a, b, crossfade, 0, rate, keyDetector, options.WindowSeconds, analyzerOptions, options.ReplayStage, to.Key, announced: true,
                    options.ReplayContinuity);
            items.Add(new TransitionItem
            {
                From = from.Name,
                To = to.Name,
                FromKey = from.Key.Name,
                ToKey = to.Key.Name,
                HardCut = cut,
                Crossfade = fade,
                HardCutWithSession = announcedCut,
                CrossfadeWithSession = announcedFade,
            });

            string route = from.Key.Name + " -> " + to.Key.Name;
            string bothShown = announcedFade is null ? string.Empty : $"{FirstShown(announcedCut)}, {FirstShown(announcedFade)}";
            Console.WriteLine(fade is null || announcedFade is null
                ? $"  {route,-26} {Describe(cut),-34} {FirstShown(announcedCut),-24} {from.Name} -> {to.Name}"
                : $"  {route,-26} {Describe(cut),-34} {Describe(fade),-34} {bothShown,-24} {from.Name} -> {to.Name}");
        }

        if (items.Count == 0)
        {
            return null;
        }

        var summary = new TransitionSummary
        {
            Pairs = items.Count,
            CrossfadeSeconds = CrossfadeSeconds,
            GapSeconds = gap > 0 ? options.TransitionGapSeconds : null,
            HardCut = Summarise(items.Select(i => i.HardCut).ToList()),
            Crossfade = gap > 0 ? null : Summarise(items.Select(i => i.Crossfade!).ToList()),
            HardCutWithSession = Summarise(items.Select(i => i.HardCutWithSession!).ToList()),
            CrossfadeWithSession = gap > 0 ? null : Summarise(items.Select(i => i.CrossfadeWithSession!).ToList()),
            Items = items,
        };

        string cutName = gap > 0 ? "with the gap" : "hard cut";
        Console.WriteLine();
        Console.WriteLine($"  {cutName,-14} {Describe(summary.HardCut)}");
        if (summary.Crossfade is { } crossfaded)
        {
            Console.WriteLine($"  {"6 s crossfade",-14} {Describe(crossfaded)}");
        }

        Console.WriteLine("  With a media session announcing the new track (the app's usual case):");
        Console.WriteLine($"  {cutName,-14} {DescribeAnnounced(summary.HardCutWithSession)}");
        if (summary.CrossfadeWithSession is { } crossfadedAnnounced)
        {
            Console.WriteLine($"  {"6 s crossfade",-14} {DescribeAnnounced(crossfadedAnnounced)}");
        }

        return summary;
    }

    /// <summary>Whether the first minute of the track, played by itself, ends with its true key on display for longest: the same test a
    /// whole-track evaluation applies, on the piece that gets spliced.</summary>
    private static bool GetsRightAlone(
        Candidate track, int rate, int maxSamples, IKeyDetector keyDetector, double windowSeconds,
        LiveAnalyzerOptions analyzerOptions, MicrophoneLevelOptions? asMicrophone, Dictionary<string, float[]> audio,
        Dictionary<string, bool> verdicts)
    {
        if (verdicts.TryGetValue(track.Path, out bool known))
        {
            return known;
        }

        bool right;
        try
        {
            float[] samples = Load(track.Path, rate, maxSamples, audio);
            IReadOnlyList<TimedReading> readings = AudioReplay.Run(
                samples, rate, keyDetector, null, windowSeconds, analyzerOptions, asMicrophone: asMicrophone);
            right = ReplayStatistics.From(readings, (double)samples.Length / rate).MostDisplayed == track.Key;
        }
        catch (Exception)
        {
            // An unreadable file is simply not usable.
            right = false;
        }

        verdicts[track.Path] = right;
        return right;
    }

    private static float[] Load(string path, int rate, int maxSamples, Dictionary<string, float[]> cache)
    {
        if (!cache.TryGetValue(path, out float[]? samples))
        {
            float[] all = AudioFileMonoSource.ReadAll(path, rate);
            samples = all.Length > maxSamples ? all[..maxSamples] : all;
            cache[path] = samples;
        }

        return samples;
    }

    /// <summary>Splices two tracks (crossfaded, or with <paramref name="gapSamples"/> of silence between them) and scores the change;
    /// <c>announced</c> has a media session announce the new track where it starts, and say <paramref name="sessionSays"/> about the audio
    /// around it.</summary>
    private static TransitionOutcome Splice(
        float[] first, float[] second, int crossfadeSamples, int gapSamples, int rate, IKeyDetector keyDetector,
        double windowSeconds, LiveAnalyzerOptions analyzerOptions, MicrophoneLevelOptions? asMicrophone, MusicalKey newKey, bool announced,
        TrackContinuity sessionSays)
    {
        float[] joined = gapSamples > 0
            ? AudioSplice.JoinWithGap(first, second, gapSamples, (int)(GapFadeSeconds * rate), out int boundarySample)
            : AudioSplice.Join(first, second, crossfadeSamples, out boundarySample);
        double boundary = (double)boundarySample / rate;
        IReadOnlyList<TimedReading> readings = AudioReplay.Run(
            joined, rate, keyDetector, null, windowSeconds, analyzerOptions, trackStartSeconds: announced ? boundary : null,
            continuity: announced ? sessionSays : TrackContinuity.None, asMicrophone: asMicrophone);
        TransitionScore score = TransitionScoring.Score(readings, (double)joined.Length / rate, boundary, newKey);
        return new TransitionOutcome
        {
            SecondsToNewKey = score.SecondsToNewKey,
            WrongSeconds = score.WrongSeconds,
            SecondsToFirstShown = score.SecondsToFirstShown,
        };
    }

    private static TransitionModeSummary Summarise(List<TransitionOutcome> outcomes)
    {
        double[] recovered = [.. outcomes.Where(o => o.SecondsToNewKey is not null).Select(o => o.SecondsToNewKey!.Value).Order()];
        double[] shown = [.. outcomes.Where(o => o.SecondsToFirstShown is not null).Select(o => o.SecondsToFirstShown!.Value).Order()];
        return new TransitionModeSummary
        {
            Pairs = outcomes.Count,
            Recovered = recovered.Length,
            RecoveredShare = (double)recovered.Length / outcomes.Count,
            MedianSecondsToNewKey = recovered.Length == 0 ? null : Statistics.Median(recovered),
            MedianSecondsToFirstShown = shown.Length == 0 ? null : Statistics.Median(shown),
            SlowestSecondsToNewKey = recovered.Length == 0 ? null : recovered[^1],
            MeanWrongSeconds = outcomes.Average(o => o.WrongSeconds),
        };
    }

    private static string Describe(TransitionOutcome outcome) => Invariant.Format(
        $"{(outcome.SecondsToNewKey is { } s ? $"new key after {s:F0} s" : "never showed")}, wrong {outcome.WrongSeconds:F0} s");

    private static string Describe(TransitionModeSummary mode) => Invariant.Format(
        $"new key shown in {mode.Recovered}/{mode.Pairs} ({mode.RecoveredShare:P0})") +
        (mode.MedianSecondsToNewKey is { } median
            ? Invariant.Format($", median {median:F0} s, slowest {mode.SlowestSecondsToNewKey:F0} s")
            : string.Empty) +
        Invariant.Format($"; wrong key on display {mode.MeanWrongSeconds:F0} s per pair on average");

    private static string FirstShown(TransitionOutcome outcome) =>
        outcome.SecondsToFirstShown is { } s ? Invariant.Format($"{s:F0} s") : "never";

    private static string DescribeAnnounced(TransitionModeSummary mode) =>
        (mode.MedianSecondsToFirstShown is { } first ? Invariant.Format($"new key first shown after a median {first:F0} s") : "new key never shown") +
        (mode.MedianSecondsToNewKey is { } settled ? Invariant.Format($", settled after {settled:F0} s") : string.Empty) +
        Invariant.Format($" ({mode.Recovered}/{mode.Pairs} settled on it); wrong key on display {mode.MeanWrongSeconds:F0} s per pair on average");
}
