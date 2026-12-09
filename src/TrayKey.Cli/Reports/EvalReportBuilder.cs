// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Cli.Scoring;

namespace TrayKey.Cli.Reports;

/// <summary>Turns the results of an evaluation into the report that is written with <c>--out</c> and compared with <c>--compare</c>.</summary>
internal static class EvalReportBuilder
{
    public static EvalReport Build(
        List<TrackResult> results, IReadOnlyList<GroupSummary>? groups, CalibrationSummary? calibration,
        TransitionSummary? transitions, string? gaps, string settings)
    {
        var tracks = results.Select(r => new TrackReport
        {
            Name = r.Track.Name,
            Folder = groups is null ? null : r.Track.FolderName,
            TrueKey = r.Track.Key?.Name,
            SettledKey = r.Overall?.Name,
            Relation = r.Track.Key is { } tk && r.Overall is { } k ? ResultMeasures.DescribeRelation(KeyComparison.Classify(tk, k)) : null,
            Mirex = r.Mirex,
            OnKeyShare = r.OnKey,
            MixableShare = r.Mixable,
            LocalOnKeyShare = r.LocalOnKey,
            LocalMixableShare = r.LocalMixable,
            SettleSeconds = r.Statistics?.FirstSettledAtSeconds,
            KeyChangesPerMinute = r.Statistics?.KeyChangesPerMinute,
            Confidence = r.Statistics?.FinalSettledKey?.Confidence,
            CamelotConfidence = r.Statistics?.FinalSettledKey?.CamelotConfidence,
            TrueBpm = r.Track.Bpm,
            TypicalBpm = r.Statistics?.TypicalBpm,
            BpmAccurate = r.Track.Bpm is { } t1 && r.Statistics?.TypicalBpm is { } b1 ? TempoComparison.IsAccurate(t1, b1) : null,
            BpmAccurateUpToOctave = r.Track.Bpm is { } t2 && r.Statistics?.TypicalBpm is { } b2 ? TempoComparison.IsAccurateUpToOctave(t2, b2) : null,
            OracleKey = r.OracleKey?.Name,
            OracleAgrees = r.OracleKey is not null && r.Overall is not null ? r.OracleKey == r.Overall : null,
        }).ToList();

        List<TrackResult> keyResults = [.. results.Where(r => r.Track.Key is not null)];
        KeySummary? keySummary = null;
        if (keyResults.Count > 0)
        {
            Dictionary<string, int> errorBreakdown = keyResults
                .Where(r => r.Overall is { } k && k != r.Track.Key)
                .GroupBy(r => ResultMeasures.DescribeRelation(KeyComparison.Classify(r.Track.Key!.Value, r.Overall!.Value)))
                .ToDictionary(g => g.Key, g => g.Count());

            keySummary = new KeySummary
            {
                TrackCount = keyResults.Count,
                ExactCount = keyResults.Count(r => r.Overall == r.Track.Key),
                ExactShare = keyResults.Average(r => r.Overall == r.Track.Key ? 1.0 : 0.0),
                MeanMirex = keyResults.Average(r => r.Mirex!.Value),
                MeanMirexBothFifths = ResultMeasures.MeanMirexBothFifths(keyResults),
                KeySignatureShare = ResultMeasures.KeySignatureShare(keyResults),
                MeanOnKeyShare = keyResults.Any(r => r.OnKey is not null)
                    ? keyResults.Where(r => r.OnKey is not null).Average(r => r.OnKey!.Value)
                    : null,
                MeanMixableShare = keyResults.Any(r => r.Mixable is not null)
                    ? keyResults.Where(r => r.Mixable is not null).Average(r => r.Mixable!.Value)
                    : null,
                MeanLocalOnKeyShare = keyResults.Any(r => r.LocalOnKey is not null)
                    ? keyResults.Where(r => r.LocalOnKey is not null).Average(r => r.LocalOnKey!.Value)
                    : null,
                MeanLocalMixableShare = keyResults.Any(r => r.LocalMixable is not null)
                    ? keyResults.Where(r => r.LocalMixable is not null).Average(r => r.LocalMixable!.Value)
                    : null,
                MedianSettleSeconds = ResultMeasures.NullIfNaN(ResultMeasures.NaNFreeMedian(
                    keyResults.Where(r => r.Statistics is not null).Select(r => r.Statistics!.FirstSettledAtSeconds ?? double.NaN))),
                KeyChangesPerMinute = ResultMeasures.KeyChangesPerMinute(keyResults),
                ErrorBreakdown = errorBreakdown,
            };
        }

        List<TrackResult> tempoResults = results.Where(r => r.Track.Bpm is not null && r.Statistics is not null).ToList();
        TempoSummary? tempoSummary = null;
        if (tempoResults.Count > 0)
        {
            int accurate = tempoResults.Count(r => r.Statistics!.TypicalBpm is { } bpm && TempoComparison.IsAccurate(r.Track.Bpm!.Value, bpm));
            int upToOctave = tempoResults.Count(r => r.Statistics!.TypicalBpm is { } bpm
                && TempoComparison.IsAccurateUpToOctave(r.Track.Bpm!.Value, bpm));
            tempoSummary = new TempoSummary
            {
                TrackCount = tempoResults.Count,
                AccurateCount = accurate,
                AccurateShare = (double)accurate / tempoResults.Count,
                AccurateUpToOctaveCount = upToOctave,
                AccurateUpToOctaveShare = (double)upToOctave / tempoResults.Count,
            };
        }

        List<TrackResult> oracleResults = [.. results.Where(r => r.Overall is not null && r.OracleKey is not null)];
        OracleSummary? oracleSummary = null;
        if (oracleResults.Count > 0)
        {
            int agree = oracleResults.Count(r => r.OracleKey == r.Overall);
            oracleSummary = new OracleSummary
            {
                TrackCount = oracleResults.Count,
                AgreementCount = agree,
                AgreementShare = (double)agree / oracleResults.Count,
            };
        }

        return new EvalReport
        {
            GeneratedAt = DateTimeOffset.UtcNow,
            Machine = MachineDescription.Current,
            Settings = settings,
            Tracks = tracks,
            Summary = new EvalSummary
            {
                TrackCount = results.Count,
                Key = keySummary,
                Tempo = tempoSummary,
                Oracle = oracleSummary,
                Groups = groups,
                Calibration = calibration,
                Transitions = transitions,
                Gaps = gaps,
            },
        };
    }
}
