// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The panel shows the tempo folded into the person's BPM range and nothing more: no buttons beside it, and no octave of the
/// person's own carried with it, by the panel's state, a track or Core.</summary>
[Collection(WindowsCollection.Name)]
public class PanelTempoTests
{
    private static PanelState Playing() => new()
    {
        Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None),
        Reading = new ListeningReading(
            ListeningState.Listening, new KeyEstimate(KeyNotation.Parse("A minor"), 0.9, 0.95, true, 15), null,
            new TempoEstimate(128, 0.9, true, 15), null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero),
    };

    [Fact]
    public void TheTempo_HasNoButtonsBesideIt()
    {
        InfoPanel panel = OffScreen.Panel();
        using (panel)
        {
            panel.ShowState(Playing());
            panel.LayOutPending();

            string[] texts = [.. TextWalk.Descendants(panel).Select(control => control.Text)];

            Assert.Contains(texts, text => text.Contains("128", StringComparison.Ordinal));
            Assert.DoesNotContain("÷2", texts);
            Assert.DoesNotContain("×2", texts);
        }
    }

    [Fact]
    public void NothingCarriesAnOctaveOfThePersonsOwn()
    {
        string[] state = [.. typeof(PanelState).GetProperties().Select(property => property.Name)];

        Assert.DoesNotContain("TempoOctaves", state);
        Assert.DoesNotContain("CanHalveTempo", state);
        Assert.DoesNotContain("CanDoubleTempo", state);
        Assert.Null(typeof(TrackEntry).GetProperty("TempoOctaves"));
        Assert.Null(typeof(TrackEntry).Assembly.GetType("TrayKey.Core.Tracking.TempoAdjustment"));
    }
}
