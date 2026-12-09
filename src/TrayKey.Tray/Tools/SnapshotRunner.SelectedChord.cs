// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Analysis;

namespace TrayKey.Tray.Tools;

internal static partial class SnapshotRunner
{
    /// <summary>The chord timeline with a chord selected: a sure one and an unsure one (chord 1), idle and playing, and zoomed in and out.</summary>
    private static void SaveSelectedChordPictures(string folder, bool dark, string theme)
    {
        (string Name, int Chord, double? PlayingAt, int Zoom)[] states =
        [
            ("selected", 2, null, 0),
            ("selected-playing", 2, 15, 0),
            ("selected-unsure", 1, null, 0),
            ("selected-unsure-playing", 1, 9, 0),
            ("selected-zoomed-in", 2, 15, 10),
            ("selected-zoomed-out", 2, 15, -10),
        ];
        foreach ((string name, int chord, double? playingAt, int zoom) in states)
        {
            SaveAnalysis(Path.Combine(folder, $"analysis-{name}-{theme}.png"), dark, window =>
            {
                window.ShowAnalysing("Strobe.flac");
                window.ShowReport(AnalysisReport());
                ChordTimeline timeline = window.TimelineForPicture;
                for (int i = 0; i < Math.Abs(zoom); i++)
                {
                    timeline.ZoomKey(Keys.Control | (zoom > 0 ? Keys.Oemplus : Keys.OemMinus));
                }

                timeline.SelectedIndex = chord;
                if (playingAt is { } at)
                {
                    window.ShowPlayingForPicture(at);
                }
            });
        }
    }
}
