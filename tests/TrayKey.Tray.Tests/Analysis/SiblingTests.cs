// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;

namespace TrayKey.Tray.Tests;

/// <summary>The analysis window is the panel's sibling, and must stay so: a view added later that forgets its ground, its name, the panel's parts or
/// the rule that a frame lays nothing out fails here, not in a picture someone has to look at.</summary>
[Collection(WindowsCollection.Name)]
public sealed class SiblingTests
{
    private static AnalysisWindow Done(SteppedTime? time = null, FakeFilePlayback? player = null)
    {
        var bindings = new AnalysisBindings(
            () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused,
            () => throw new InvalidOperationException("no parts"), (_, _) => { })
        {
            NewPlayer = () => player ?? new FakeFilePlayback { Duration = 274 },
        };
        AnalysisWindow window = OffScreen.Shown(new AnalysisWindow(bindings, time ?? new SteppedTime(), () => true));
        window.ShowAnalysing(@"C:\music\deadmau5 - Strobe.flac");
        window.ShowReport(SnapshotRunner.AnalysisReport(beats: true));
        return window;
    }

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));

    private static IEnumerable<Control> Ancestors(Control control)
    {
        for (Control? up = control.Parent; up is not null; up = up.Parent)
        {
            yield return up;
        }
    }

    private static ThemePalette? PaletteOf(Control control) =>
        control.GetType().GetProperty("Palette", BindingFlags.Public | BindingFlags.Instance) is { } property
        && property.PropertyType == typeof(ThemePalette) && property.CanRead
            ? (ThemePalette)property.GetValue(control)!
            : null;

    /// <summary>Runs <paramref name="check"/> with the window built under each of the three themes the app has.</summary>
    private static void InEveryTheme(Action<string> check)
    {
        bool? dark = WindowsTheme.ForcedDark;
        bool highContrast = WindowsTheme.ForcedHighContrast;
        try
        {
            foreach ((string name, bool? forceDark, bool contrast) in new (string, bool?, bool)[]
            {
                ("light", false, false), ("dark", true, false), ("high contrast", true, true),
            })
            {
                (WindowsTheme.ForcedDark, WindowsTheme.ForcedHighContrast) = (forceDark, contrast);
                check(name);
            }
        }
        finally
        {
            (WindowsTheme.ForcedDark, WindowsTheme.ForcedHighContrast) = (dark, highContrast);
        }
    }

    [Fact]
    public void EveryView_IsPaintedOnItsGround()
    {
        InEveryTheme(theme =>
        {
            using AnalysisWindow window = Done();
            ThemePalette palette = WindowsTheme.Palette;
            var wrong = new List<string>();
            int checkedViews = 0;
            foreach (Control control in All(window))
            {
                if (PaletteOf(control) is not { } own || control is Card)
                {
                    continue;       // a card paints its own ground: it is the ground of what is in it
                }

                checkedViews++;
                Control[] up = [.. Ancestors(control)];
                Color ground = up.Any(parent => parent.Name == "AnalysisFoot") ? palette.Surface
                    : up.Any(parent => parent is Card) ? palette.Card
                    : palette.Base;
                if (own.Text != palette.Text || (own.Surface != ground && !PaintsItsOwnFill(control)))
                {
                    wrong.Add($"{control.Name} ({control.GetType().Name}) in {theme}");
                }
            }

            Assert.Empty(wrong);
            Assert.True(checkedViews >= 8, "the walk found the views: " + checkedViews);
        });
    }

    /// <summary>Buttons and the choice box fill themselves with their own colours; their <c>Surface</c> is only the corners' backing.</summary>
    private static bool PaintsItsOwnFill(Control control) => control is FluentButton or ChoiceBox or IconButton;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryModuleAndView_HasAName(bool spanish)
    {
        using (LanguageScope.Use(spanish ? UiLanguage.Spanish : UiLanguage.English))
        {
            using AnalysisWindow window = Done();
            string[] nameless =
            [
                .. All(window)
                    .Where(control => control is Card or KeyTile or NotesView or ChipStrip or ChordTimeline or TempoLane or WaveformStrip
                        || (control.TabStop && control.CanSelect && control is not RestingFocus))       // the resting control does nothing
                    .Where(control => string.IsNullOrWhiteSpace(control.AccessibleName) && string.IsNullOrWhiteSpace(control.Text))
                    .Select(control => $"{control.Name} ({control.GetType().Name})"),
            ];

            Assert.Empty(nameless);
        }
    }

    [Fact]
    public void TheTileAndNotes_AreThePanels()
    {
        using AnalysisWindow window = Done();
        using InfoPanel panel = OffScreen.Panel();

        Assert.Same(typeof(KeyTile), window.Tile.GetType());
        Assert.Same(typeof(NotesView), window.Notes.GetType());
        Assert.Equal(panel.Tile.GetType(), window.Tile.GetType());
        Assert.Equal(panel.Notes.BarBoundsForTest(0).Width, window.Notes.BarBoundsForTest(0).Width);
    }

    [Fact]
    public void AFrameNeverLaysOut()
    {
        var time = new SteppedTime();
        var fake = new FakeFilePlayback { Duration = 274 };
        using AnalysisWindow window = Done(time, fake);
        window.TogglePlayback();
        window.SeekTo(10.1);
        int before = window.LayoutCount;

        for (int frame = 0; frame < 120; frame++)
        {
            time.Advance(TimeSpan.FromMilliseconds(16));
            window.Clock.TickForTest();
        }

        Assert.True(window.Clock.IsRunning, "the song is playing with motion on, so the clock runs");
        Assert.Equal(before, window.LayoutCount);
    }

    [Fact]
    public void NoNestedTables()
    {
        using AnalysisWindow window = Done();

        TableLayoutPanel[] inside = [.. All(window).OfType<TableLayoutPanel>().Where(table => Ancestors(table).Any(up => up is TableLayoutPanel))];

        Assert.Empty(inside);
    }
}
