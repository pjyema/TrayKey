// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The scrolling window: content as wide as the viewport less a gutter that is always reserved, a thin scroll bar, focus brought into view,
/// Page Up, Page Down, Home and End, and the mouse wheel (which scrolls the page even over a closed choice box).</summary>
[Collection(WindowsCollection.Name)]
public class ScrollViewportTests : IDisposable
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);
    private readonly Func<int> savedLines = WheelRouter.LinesPerNotch;

    public ScrollViewportTests() => WheelRouter.LinesPerNotch = () => 3;

    public void Dispose()
    {
        WheelRouter.LinesPerNotch = savedLines;
        GC.SuppressFinalize(this);
    }

    /// <summary>Content that says how tall it needs to be, with a button near the top, a text box, a choice box and a button near the
    /// bottom.</summary>
    private sealed class Tall(int height) : Panel
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int WantedHeight { get; set; } = height;

        public override Size GetPreferredSize(Size proposedSize) => new(proposedSize.Width, WantedHeight);
    }

    private static (Form Window, ScrollViewport Viewport, Tall Content, Button Top, Button Bottom, ChoiceBox Choice, TextBox Text) Shown(
        int contentHeight = 1000)
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        var content = new Tall(contentHeight) { BackColor = palette.Base };
        var top = new Button { Location = new Point(10, 100), Size = new Size(80, 30) };
        var text = new TextBox { Location = new Point(10, 300), Width = 120 };
        var choice = new ChoiceBox { Location = new Point(10, 500), Palette = palette };
        choice.Items.AddRange(["One", "Two", "Three"]);
        choice.SelectedIndex = 0;
        var bottom = new Button { Location = new Point(10, 900), Size = new Size(80, 30) };
        content.Controls.AddRange([top, text, choice, bottom]);
        var viewport = new ScrollViewport(content) { Palette = palette, BackColor = palette.Base, Bounds = new Rectangle(20, 20, 300, 200) };
        var window = new Form { BackColor = palette.Base, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(340, 240) };
        window.Controls.Add(viewport);
        OffScreen.Shown(window);
        viewport.Refit();
        return (window, viewport, content, top, bottom, choice, text);
    }

    [Theory]
    [InlineData(96, 300, 284)]
    [InlineData(144, 450, 426)]
    [InlineData(192, 600, 568)]
    public void TheContentIsAsWideAsTheViewportLessTheGutter_AtEveryDpi(int dpi, int width, int expected)
    {
        Assert.Equal(expected, ScrollViewport.ContentWidthAt(width, dpi));
    }

    [Fact]
    public void TheContentFillsTheViewportLessTheGutter_AndIsAsTallAsItSays_TheBarSitsInTheGutter()
    {
        (Form window, ScrollViewport viewport, Tall content, _, _, _, _) = Shown();
        using (window)
        {
            Assert.Equal(new Rectangle(0, 0, 284, 1000), content.Bounds);
            Assert.True(viewport.Scrolls);
            Assert.Equal(new Rectangle(284, 0, 16, 200), viewport.Bar.Bounds);
            Assert.True(viewport.Bar.Visible);
            Assert.Equal(1000, viewport.ContentHeight);
            Assert.Equal(1000, viewport.Bar.Maximum);
            Assert.Equal(200, viewport.Bar.LargeChange);
        }
    }

    [Fact]
    public void TheGutterIsReservedWhetherOrNotThereIsAnythingToScroll()
    {
        (Form window, ScrollViewport viewport, Tall content, _, _, _, _) = Shown(contentHeight: 150);
        using (window)
        {
            Assert.False(viewport.Scrolls);
            Assert.False(viewport.Bar.Visible);
            Assert.Equal(284, content.Width);

            content.WantedHeight = 900;
            viewport.Refit();

            Assert.True(viewport.Bar.Visible);
            Assert.Equal(284, content.Width);       // nothing moved when the bar appeared
        }
    }

    [Fact]
    public void TheOffsetIsKeptBetweenTheTopAndWhatDoesNotFit_AndTheContentFollowsIt()
    {
        (Form window, ScrollViewport viewport, Tall content, _, _, _, _) = Shown();
        using (window)
        {
            viewport.Offset = 5000;
            Assert.Equal(800, viewport.Offset);
            Assert.Equal(-800, content.Top);
            Assert.Equal(800, viewport.Bar.Value);

            viewport.Offset = -10;
            Assert.Equal(0, viewport.Offset);
            Assert.Equal(0, content.Top);
        }
    }

    [Fact]
    public void WhenTheContentGetsShorter_TheOffsetFollowsItBack()
    {
        (Form window, ScrollViewport viewport, Tall content, _, _, _, _) = Shown();
        using (window)
        {
            viewport.Offset = 800;

            content.WantedHeight = 500;
            viewport.Refit();

            Assert.Equal(300, viewport.Offset);
            content.WantedHeight = 100;
            viewport.Refit();
            Assert.Equal(0, viewport.Offset);
            Assert.Equal(0, content.Top);
        }
    }

    [Fact]
    public void ThePeopleMovingTheBar_MovesTheContent()
    {
        (Form window, ScrollViewport viewport, Tall content, _, _, _, _) = Shown();
        using (window)
        {
            var below = new Point(viewport.Bar.Width - 2, viewport.Bar.Height - 5);
            WidgetPictures.Mouse(viewport.Bar, MouseMessage.LeftDown, below);
            WidgetPictures.Mouse(viewport.Bar, MouseMessage.LeftUp, below);

            Assert.Equal(200, viewport.Offset);
            Assert.Equal(-200, content.Top);
        }
    }

    [Theory]
    [InlineData(20, 60, 100)]         // well inside: stays
    [InlineData(8, 192, 100)]         // exactly at the margins: stays
    [InlineData(-20, 20, 72)]         // above the top: its top goes to the margin, 28 up
    [InlineData(150, 230, 138)]       // below the bottom: its bottom goes to the margin, 38 down
    [InlineData(10, 400, 102)]        // taller than the room: its top goes to the margin
    public void TheOffsetThatShowsASpan_InAViewportOf200WithAMarginOf8_FromAnOffsetOf100(int top, int bottom, int expected)
    {
        Assert.Equal(expected, ScrollViewport.OffsetToShow(top, bottom, height: 200, margin: 8, current: 100));
    }

    [Fact]
    public void FocusingAControlBelowTheView_ScrollsItIntoView_AndOneAboveScrollsBack()
    {
        (Form window, ScrollViewport viewport, _, Button top, Button bottom, _, _) = Shown();
        using (window)
        {
            int margin = window.LogicalToDeviceUnits(8);

            bottom.Focus();
            Rectangle shown = viewport.RectangleToClient(bottom.RectangleToScreen(bottom.ClientRectangle));
            Assert.True(shown.Bottom <= viewport.ClientSize.Height - margin + 1 && shown.Top >= margin - 1, $"{shown} in {viewport.ClientSize}");

            top.Focus();
            shown = viewport.RectangleToClient(top.RectangleToScreen(top.ClientRectangle));
            Assert.True(shown.Top >= margin - 1 && shown.Bottom <= viewport.ClientSize.Height, $"{shown} in {viewport.ClientSize}");
            Assert.Equal(100 - margin, viewport.Offset);       // the button is at y=100 on the content: its top is the margin from the viewport's
        }
    }

    [Fact]
    public void PageDownPageUpHomeAndEnd_Scroll_WhenTheControlWithTheFocusDoesNotUseThem()
    {
        (Form window, ScrollViewport viewport, _, Button top, _, ChoiceBox choice, _) = Shown();
        using (window)
        {
            top.Focus();
            int page = viewport.ClientSize.Height - viewport.LineHeight;

            Assert.True(viewport.HandleKey(Keys.PageDown));
            Assert.Equal(page, viewport.Offset);

            Assert.True(viewport.HandleKey(Keys.PageUp));
            Assert.Equal(0, viewport.Offset);

            Assert.True(viewport.HandleKey(Keys.End));
            Assert.Equal(800, viewport.Offset);

            Assert.True(viewport.HandleKey(Keys.Home));
            Assert.Equal(0, viewport.Offset);

            choice.Focus();         // a closed choice box does not use them either: the page scrolls and the choice is left alone
            Assert.True(viewport.HandleKey(Keys.PageDown));
            Assert.Equal(0, choice.SelectedIndex);

            Assert.False(viewport.HandleKey(Keys.A));
        }
    }

    [Fact]
    public void ATextBox_KeepsTheKeysItUses()
    {
        (Form window, ScrollViewport viewport, _, _, _, _, TextBox text) = Shown();
        using (window)
        {
            text.Focus();
            int where = viewport.Offset;       // focusing it brought it into view

            Assert.False(viewport.HandleKey(Keys.End));
            Assert.Equal(where, viewport.Offset);
        }
    }

    [Fact]
    public void WithNothingToScroll_TheKeysAreLeftToTheControl()
    {
        (Form window, ScrollViewport viewport, _, Button top, _, _, _) = Shown(contentHeight: 150);
        using (window)
        {
            top.Focus();

            Assert.False(viewport.HandleKey(Keys.PageDown));
        }
    }

    [Fact]
    public void TheWheelOverAControlOnTheContent_ScrollsThreeLinesANotch_TowardsThePersonIsDown()
    {
        (Form window, ScrollViewport viewport, _, Button top, _, _, _) = Shown();
        using (window)
        {
            Assert.True(WheelRouter.Route(top.Handle, -120));
            Assert.Equal(3 * viewport.LineHeight, viewport.Offset);

            Assert.True(WheelRouter.Route(top.Handle, 120));
            Assert.Equal(0, viewport.Offset);
        }
    }

    [Fact]
    public void TheWheelOverAClosedChoiceBox_ScrollsThePage_AndLeavesTheChoiceAlone()
    {
        (Form window, ScrollViewport viewport, _, _, _, ChoiceBox choice, _) = Shown();
        using (window)
        {
            Assert.True(WheelRouter.Route(choice.Handle, -120));

            Assert.True(viewport.Offset > 0);
            Assert.Equal(0, choice.SelectedIndex);
        }
    }

    [Fact]
    public void TheWheelOverTheScrollBar_ScrollsToo()
    {
        (Form window, ScrollViewport viewport, _, _, _, _, _) = Shown();
        using (window)
        {
            Assert.True(WheelRouter.Route(viewport.Bar.Handle, -120));
            Assert.True(viewport.Offset > 0);
            Assert.Equal(viewport.Offset, viewport.Bar.Value);
        }
    }

    [Fact]
    public void SmallDeltas_FromATouchpad_AddUpToALine()
    {
        (Form window, ScrollViewport viewport, _, Button top, _, _, _) = Shown();
        using (window)
        {
            WheelRouter.LinesPerNotch = () => 1;
            for (int i = 0; i < 8; i++)
            {
                _ = WheelRouter.Route(top.Handle, -15);            // eight fifteenths of a notch
            }

            Assert.Equal(viewport.LineHeight, viewport.Offset);
        }
    }

    [Fact]
    public void AWheelSetToPages_ScrollsAPageANotch()
    {
        (Form window, ScrollViewport viewport, _, Button top, _, _, _) = Shown();
        using (window)
        {
            WheelRouter.LinesPerNotch = () => -1;

            _ = WheelRouter.Route(top.Handle, -120);

            Assert.Equal(viewport.PageHeight, viewport.Offset);
        }
    }

    [Fact]
    public void WhenThereIsNothingToScroll_TheWheelIsNotTaken()
    {
        (Form window, _, _, Button top, _, _, _) = Shown(contentHeight: 150);
        using (window)
        {
            Assert.False(WheelRouter.Route(top.Handle, -120));
        }
    }

    [Fact]
    public void AChoiceBoxWithItsListOpen_KeepsItsOwnWheel()
    {
        (Form window, ScrollViewport viewport, _, _, _, ChoiceBox choice, _) = Shown();
        using (window)
        {
            choice.DroppedDown = true;
            try
            {
                Assert.False(WheelRouter.Route(choice.Handle, -120));
                Assert.Equal(0, viewport.Offset);
            }
            finally
            {
                choice.DroppedDown = false;
            }
        }
    }

    [Fact]
    public void TheRouterIsInstalledWhileAViewportHasAHandle_AndOnlyThen()
    {
        (Form first, ScrollViewport one, _, _, _, _, _) = Shown();
        Assert.True(WheelRouter.IsAttached);
        (Form second, ScrollViewport two, _, _, _, _, _) = Shown();
        Assert.NotSame(one, two);

        first.Dispose();
        Assert.True(WheelRouter.IsAttached, "one viewport is left");

        second.Dispose();
        Assert.False(WheelRouter.IsAttached);
    }

    [Fact]
    public void ThePalette_ReachesTheBar()
    {
        (Form window, ScrollViewport viewport, _, _, _, _, _) = Shown();
        using (window)
        {
            ThemePalette dark = WindowsTheme.Of(dark: true, Accent);

            viewport.Palette = dark;

            Assert.Equal(dark, viewport.Bar.Palette);
        }
    }

    [Fact]
    public void ResizingTheViewport_RefitsTheContentAndTheBar()
    {
        (Form window, ScrollViewport viewport, Tall content, _, _, _, _) = Shown();
        using (window)
        {
            viewport.Offset = 800;

            viewport.Height = 600;

            Assert.Equal(400, viewport.Offset);       // 1000 - 600
            Assert.Equal(600, viewport.Bar.Height);
            Assert.Equal(600, viewport.Bar.LargeChange);
            Assert.Equal(284, content.Width);
        }
    }
}
