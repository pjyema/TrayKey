// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.ChordDetection;
using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Analysis;

/// <summary>The detectors one analysis of a song runs, all new: the key detector the panel uses (the basic one without a key model), the tempo
/// detector, a beat
/// follower, the chord model when it is here (the window says so when it is not) and a notes profiler. Made on a pool thread, once for each analysis;
/// the analysis disposes them.</summary>
internal static class AnalysisParts
{
    public delegate IKeyDetector KeyDetectorMaker(out KeyDetectionMode mode, out string problem);

    /// <summary>What the key and BPM of <see cref="Make"/> are read with, and nothing else.</summary>
    public static SongAnalyzerParts MakeKeyAndTempo(KeyDetectorMaker key, double windowSeconds) => new(
        key(out _, out _), new SpectralFluxTempoDetector(SKeyOnnxKeyDetector.ModelSampleRate), null, null, null, null,
        WindowSeconds: windowSeconds);

    public static SongAnalyzerParts Make(KeyDetectorMaker key, Func<IBeatFollower> beats, double windowSeconds, Action<string, string> log)
    {
        TrayKeyOnnxChordDetector? chords = null;
        ChordCrf? crf = null;
        if (ModelLocator.TryReadChordModel(out ChordModelData? model, out string reason))
        {
            chords = new TrayKeyOnnxChordDetector(model);
            crf = model.Crf;
        }
        else
        {
            log("analysis", $"no chord model: {reason}");
        }

        return new SongAnalyzerParts(
            key(out _, out _), new SpectralFluxTempoDetector(SKeyOnnxKeyDetector.ModelSampleRate), beats(), chords, crf,
            new ChromaProfiler(SKeyOnnxKeyDetector.ModelSampleRate), WindowSeconds: windowSeconds);
    }
}
