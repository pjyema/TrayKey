// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The row of chips that says which stages of the analysis are waiting, working and done: what each looks like, what a screen reader
/// is told, and that the row wraps instead of running off the edge.</summary>
[Collection(WindowsCollection.Name)]
public sealed class StageChipsTests
{
    private static ThemePalette OnBase(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark);
        return AnalysisGround.On(palette, palette.Base);
    }

    private static (Form Host, StageChips Chips) Shown(int logicalWidth, ThemePalette palette)
    {
        var host = new Form { BackColor = palette.Surface };
        var chips = new StageChips { Palette = palette, Location = Point.Empty };
        chips.ApplyText();
        host.Controls.Add(chips);
        OffScreen.Shown(host);
        chips.Size = chips.GetPreferredSize(new Size(host.LogicalToDeviceUnits(logicalWidth), 0));
        return (host, chips);
    }

    [Fact]
    public void AChip_ShowsItsState_AndSaysItInItsName()
    {
        ThemePalette palette = OnBase(dark: true);
        (Form host, StageChips chips) = Shown(560, palette);
        using (host)
        {
            Assert.Equal("Chords: waiting", chips.AccessibilityObject.GetChild(3)!.Name);

            chips.Set(SongStage.Chords, ChipState.Working);
            Assert.Equal("Chords: working", chips.AccessibilityObject.GetChild(3)!.Name);
            chips.Set(SongStage.Chords, ChipState.Done);
            Assert.Equal("Chords: done", chips.AccessibilityObject.GetChild(3)!.Name);

            using var picture = new Bitmap(chips.Width, chips.Height);
            chips.DrawToBitmap(picture, new Rectangle(Point.Empty, chips.Size));
            Rectangle done = chips.ChipBoundsForTest(SongStage.Chords), waiting = chips.ChipBoundsForTest(SongStage.Reading);
            int inset = host.LogicalToDeviceUnits(3);

            Assert.Equal(palette.Fill.ToArgb(), picture.GetPixel(done.Left + inset, done.Top + (done.Height / 2)).ToArgb());
            Assert.Equal(palette.Surface.ToArgb(), picture.GetPixel(waiting.Left + inset, waiting.Top + (waiting.Height / 2)).ToArgb());
        }
    }

    [Fact]
    public void TheRow_WrapsToASecondLine_WhenTheColumnIsNarrow_AndNoChipRunsPastIt()
    {
        (Form host, StageChips chips) = Shown(560, OnBase(dark: false));
        using (host)
        {
            int oneLine = chips.Height;
            int narrow = host.LogicalToDeviceUnits(260);
            chips.Size = chips.GetPreferredSize(new Size(narrow, 0));

            Assert.True(chips.Height > oneLine, $"{chips.Height} px tall in {narrow} px, against {oneLine} on one line");
            foreach (SongStage stage in new[] { SongStage.Reading, SongStage.KeyAndTempo, SongStage.Beats, SongStage.Chords, SongStage.Notes })
            {
                Assert.True(chips.ChipBoundsForTest(stage).Right <= narrow, $"{stage} runs past {narrow}");
            }
        }
    }

    [Fact]
    public void ALeftOutChip_IsNotInTheRowOrTheAccessibleList()
    {
        (Form host, StageChips chips) = Shown(560, OnBase(dark: false));
        using (host)
        {
            chips.LeaveOut(SongStage.Beats);

            Rectangle first = chips.ChipBoundsForTest(SongStage.Reading), last = chips.ChipBoundsForTest(SongStage.Notes);
            Assert.Equal(Rectangle.Empty, chips.ChipBoundsForTest(SongStage.Beats));
            Assert.InRange(chips.Width - last.Right - first.Left, -1, 1);        // the four that are left are placed again, centred
            Assert.True(chips.ChipBoundsForTest(SongStage.Chords).Left > chips.ChipBoundsForTest(SongStage.KeyAndTempo).Right);
            Assert.Equal(4, chips.ChipCount);
            Assert.Equal(4, chips.AccessibilityObject.GetChildCount());
            Assert.Equal(AccessibleRole.List, chips.AccessibilityObject.Role);
        }
    }
}
