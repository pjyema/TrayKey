// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The selected chord's border: one rule for every block, in every theme and state.</summary>
[Collection("Windows")]
public sealed class ChordSelectionTests
{
    public static TheoryData<bool, bool> RingStates => new() { { false, false }, { false, true }, { true, false }, { true, true } };

    [Theory]
    [MemberData(nameof(RingStates))]
    public void TheSelectedBlocksBorder_IsOneColourOneThicknessAndOneShape_OnEveryFill_Playing_Focused_OrNot(bool playing, bool focused)
    {
        foreach (ThemePalette palette in new[] { WindowsTheme.Of(dark: false), WindowsTheme.Of(dark: true), WindowsTheme.HighContrastBlack })
        {
            // Two chords of different fills, one selected at a time; the second one unsure.
            ChordSegment[] chords =
            [
                new ChordSegment(0, 8, new Chord(0, ChordQuality.Major)),
                new ChordSegment(8, 16, new Chord(7, ChordQuality.Minor), Confidence: 0.2),
            ];
            foreach (int index in new[] { 0, 1 })
            {
                using var timeline = new ChordTimeline { Width = 800, Height = 200 };
                timeline.Set(chords, 16, new MusicalKey(0, KeyMode.Major), Accidentals.Automatic);
                timeline.Palette = palette;
                timeline.FocusCueForTest = focused;
                timeline.SelectedIndex = index;
                timeline.PlayheadSeconds = playing ? (index * 8) + 4 : -1;
                using var bitmap = new Bitmap(timeline.Width, timeline.Height);

                timeline.DrawToBitmap(bitmap, new Rectangle(0, 0, timeline.Width, timeline.Height));

                int ring = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalSelectionRing);
                int top = timeline.LogicalToDeviceUnits(ChordTimeline.LogicalRulerHeight);
                int height = timeline.LogicalToDeviceUnits(44);
                int left = timeline.Geometry.XOf(index * 8);
                int right = timeline.Geometry.XOf((index + 1) * 8) - 2;
                int middle = (left + right) / 2;
                // Along every side but the playhead's own column: the same colour, ring pixels deep, and the pixel inside it is not the ring's.
                foreach (int offset in new[] { 0, ring - 1 })
                {
                    Assert.Equal(palette.Text.ToArgb(), bitmap.GetPixel(middle - 40, top + offset).ToArgb());
                    Assert.Equal(palette.Text.ToArgb(), bitmap.GetPixel(middle - 40, top + height - 1 - offset).ToArgb());
                    Assert.Equal(palette.Text.ToArgb(), bitmap.GetPixel(left + offset, top + (height / 2)).ToArgb());
                    Assert.Equal(palette.Text.ToArgb(), bitmap.GetPixel(right - offset, top + (height / 2)).ToArgb());
                }

                Assert.Equal(palette.Surface.ToArgb(), bitmap.GetPixel(middle - 40, top + ring).ToArgb());
                Assert.Equal(palette.Surface.ToArgb(), bitmap.GetPixel(middle - 40, top + height - 1 - ring).ToArgb());
            }
        }
    }

    [Fact]
    public void TheSelectionBorder_IsTheTextColour_NeverTheFillsNameColour()
    {
        foreach (ThemePalette palette in new[] { WindowsTheme.Of(dark: false), WindowsTheme.Of(dark: true), WindowsTheme.HighContrastBlack })
        {
            Assert.Equal(palette.Text, ChordColours.SelectionOn(palette));
            Assert.Equal(palette.Surface, ChordColours.KeylineOn(palette));
        }
    }

    [Fact]
    public void TheSelectionsStrips_AreTheOutermostPixels_AndTheKeylineJustInsideThem_NoneOverAnother()
    {
        (Rectangle[] ring, Rectangle[] keyline) = ChordTimeline.SelectionStrips(new Rectangle(10, 20, 40, 30), 2, 1);

        Assert.Equal(WaveformStrip.Edges(new Rectangle(10, 20, 40, 30), 2), ring);
        Assert.Equal(WaveformStrip.Edges(new Rectangle(12, 22, 36, 26), 1), keyline);
        Assert.Empty(ChordTimeline.SelectionStrips(new Rectangle(0, 0, 4, 30), 2, 1).Keyline);       // no room inside the ring: the ring alone
    }
}
