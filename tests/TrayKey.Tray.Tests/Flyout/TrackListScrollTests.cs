// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The recent tracks' scroll bar: the system's is never shown, a thin one beside the list is, only when there are more rows than the
/// two that fit, and it follows what the list shows and moves it (drag, page, key, wheel).</summary>
[Collection(WindowsCollection.Name)]
public partial class TrackListScrollTests
{
    private const int GwlStyle = -16;
    private const long WsVerticalScroll = 0x00200000;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetWindowLongPtr(nint window, int index);

    private static PanelState State(int tracks)
    {
        var estimate = new KeyEstimate(KeyNotation.Parse("A minor"), 0.8, 0.9, true, 15);
        TrackEntry[] recent = [.. Enumerable.Range(0, tracks).Select(index => new TrackEntry(new NowPlaying($"Track {index}", "Artist", "Spotify"),
            estimate, new TempoEstimate(120 + index, 0.9, true, 15)))];
        return new PanelState
        {
            Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None),
            Reading = new ListeningReading(
                ListeningState.Listening, estimate, null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false,
                TimeSpan.Zero),
            Recent = recent,
        };
    }

    private static (InfoPanel Panel, TrackList List, ThinScrollBar Bar) Open(int tracks)
    {
        InfoPanel panel = OffScreen.Panel();
        panel.ShowState(State(tracks));
        panel.LayOutPending();
        TrackList list = TextWalk.Descendants(panel).OfType<TrackList>().Single();
        ThinScrollBar bar = TextWalk.Descendants(panel).OfType<ThinScrollBar>().Single();
        return (panel, list, bar);
    }

    private static bool HasSystemScrollBar(TrackList list) => (GetWindowLongPtr(list.Handle, GwlStyle) & WsVerticalScroll) != 0;

    [Fact]
    public void TheSystemsScrollBar_IsNeverThere_NotAfterRowsAreAddedScrolledSelectedOrReplaced()
    {
        (InfoPanel panel, TrackList list, _) = Open(10);
        using (panel)
        {
            Assert.False(HasSystemScrollBar(list));

            list.TopIndex = 3;
            Assert.False(HasSystemScrollBar(list));

            list.SelectedIndex = 9;
            Assert.False(HasSystemScrollBar(list));

            panel.ShowState(State(14));
            panel.LayOutPending();
            list.SelectedIndex = 0;
            list.TopIndex = 5;
            Assert.False(HasSystemScrollBar(list));
        }
    }

    [Fact]
    public void TheBarIsThereOnlyWhenThereAreMoreRowsThanFit()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(6);
        using (panel)
        {
            Assert.True(bar.Visible);
            Assert.True(bar.Scrollable);

            panel.ShowState(State(2));
            panel.LayOutPending();

            Assert.False(bar.Visible, "two rows fit");
            Assert.Equal(list.Parent!.ClientSize.Width, list.Width);       // the list takes the room the bar had
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void WithTwoRowsOrFewerOnTheFirstState_TheListIsAsWideAsItsHost_NoRoomIsKeptForABarThatIsNotThere(int tracks)
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(tracks);
        using (panel)
        {
            Assert.False(bar.Visible);
            Assert.Equal(list.Parent!.ClientSize.Width, list.Width);
        }
    }

    [Fact]
    public void WithThreeRowsOrMore_TheListIsNarrowerByTheBar()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(3);
        using (panel)
        {
            Assert.True(bar.Visible);
            Assert.Equal(list.Parent!.ClientSize.Width - bar.Width, list.Width);
        }
    }

    [Fact]
    public void TheBarSitsToTheRightOfTheList_TwelveLogicalPixelsWide_NeverUnderIt()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(8);
        using (panel)
        {
            Assert.Equal(panel.LogicalToDeviceUnits(12), bar.Width);
            Assert.Equal(list.Parent!.ClientSize.Width, bar.Right);
            Assert.Equal(bar.Left, list.Right);
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(5, 2)]
    [InlineData(20, 2)]
    public void TheListIsAsTallAsTwoRowsAtMost(int tracks, int rowsShown)
    {
        (InfoPanel panel, TrackList list, _) = Open(tracks);
        using (panel)
        {
            Assert.Equal(rowsShown * list.RowHeight, list.Parent!.Height);
        }
    }

    [Fact]
    public void WithFiveTracks_TheWheelReachesTheFifth()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(5);
        using (panel)
        {
            Assert.Equal(0, list.TopIndex);
            Assert.True(bar.Visible);

            Assert.True(WheelRouter.Route(list.Handle, -120));
            Assert.True(WheelRouter.Route(list.Handle, -120));

            Assert.Equal(5 - 2, list.TopIndex);          // the fourth and the fifth show
            Assert.Equal("100 %", bar.AccessibilityObject.Value);
        }
    }

    [Fact]
    public void TheBarFollowsWhatTheListShows()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(10);
        using (panel)
        {
            int row = list.ItemHeight;

            Assert.Equal(10 * row, bar.Maximum);
            Assert.Equal(2 * row, bar.LargeChange);       // two rows show
            Assert.Equal(0, bar.Value);

            list.TopIndex = 3;
            Assert.Equal(3 * row, bar.Value);

            list.SelectedIndex = 9;          // a key or a click that shows the last row moves the list, and the bar with it
            Assert.Equal(list.TopIndex * row, bar.Value);
            Assert.True(list.GetItemRectangle(9).Bottom <= list.ClientRectangle.Bottom + 1);
        }
    }

    [Fact]
    public void DraggingTheThumbToTheEnd_ShowsTheLastRow()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(10);
        using (panel)
        {
            Rectangle thumb = ThinScrollBar.ThumbAt(bar.ClientSize, bar.Maximum, bar.LargeChange, bar.Value, wide: false, bar.DeviceDpi);
            var grab = new Point(bar.Width - 2, thumb.Top + (thumb.Height / 2));

            WidgetPictures.Mouse(bar, MouseMessage.LeftDown, grab);
            WidgetPictures.Mouse(bar, MouseMessage.Move, new Point(grab.X, grab.Y + 5000));
            WidgetPictures.Mouse(bar, MouseMessage.LeftUp, new Point(grab.X, grab.Y + 5000));

            Assert.True(list.GetItemRectangle(9).Bottom <= list.ClientRectangle.Bottom + 1, "the last row is in view");
            Assert.Equal(10 - 2, list.TopIndex);
        }
    }

    [Fact]
    public void PressingTheTrackBelowTheThumb_PagesTheListDown_ByTheRowsThatShow()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(12);
        using (panel)
        {
            const int Visible = 2;
            var below = new Point(bar.Width - 2, bar.Height - 3);

            WidgetPictures.Mouse(bar, MouseMessage.LeftDown, below);
            WidgetPictures.Mouse(bar, MouseMessage.LeftUp, below);

            Assert.Equal(Visible, list.TopIndex);
        }
    }

    [Fact]
    public void TheWheelOverTheList_ScrollsThreeRowsANotch_AndSmallDeltasAddUp()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(14);
        using (panel)
        {
            Assert.True(WheelRouter.Route(list.Handle, -120));
            Assert.Equal(3, list.TopIndex);
            Assert.Equal(3 * list.ItemHeight, bar.Value);

            WheelRouter.LinesPerNotch = () => 1;
            try
            {
                for (int i = 0; i < 8; i++)
                {
                    _ = WheelRouter.Route(list.Handle, -15);       // eight fifteenths of a notch
                }

                Assert.Equal(4, list.TopIndex);
            }
            finally
            {
                WheelRouter.LinesPerNotch = () => SystemInformation.MouseWheelScrollLines;
            }
        }
    }

    [Fact]
    public void WhenEveryRowFits_TheWheelIsNotTaken()
    {
        (InfoPanel panel, TrackList list, _) = Open(2);
        using (panel)
        {
            Assert.False(WheelRouter.Route(list.Handle, -120));
        }
    }

    [Fact]
    public void ThePanelsWheelRouter_IsInstalledWhileThePanelHasAWindow()
    {
        (InfoPanel panel, _, _) = Open(6);
        Assert.True(WheelRouter.IsAttached);
        panel.Dispose();
        Assert.False(WheelRouter.IsAttached);
    }

    [Fact]
    public void APressOnTheBar_DoesNotStartAMoveOfThePanel()
    {
        (InfoPanel panel, _, ThinScrollBar bar) = Open(6);
        using (panel)
        {
            Assert.False(PanelMove.StartsAMove(bar));
        }
    }

    [Fact]
    public void TheBarIsAScrollBarWithAPercentage_AtTheEndItIsHundred()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(10);
        using (panel)
        {
            Assert.Equal(AccessibleRole.ScrollBar, bar.AccessibilityObject.Role);
            Assert.Equal("0 %", bar.AccessibilityObject.Value);

            list.TopIndex = 10 - 2;

            Assert.Equal("100 %", bar.AccessibilityObject.Value);
        }
    }

    [Fact]
    public void TheBarTakesThePalettesColours_WhenThePanelDoes()
    {
        (InfoPanel panel, TrackList list, ThinScrollBar bar) = Open(6);
        using (panel)
        {
            Assert.Equal(list.BackColor, bar.BackColor);
            Assert.NotNull(bar.Palette);
            Assert.Equal(bar.Palette.Surface, list.BackColor);
        }
    }
}
