// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The thin scroll bar: its geometry at any DPI, thin at rest and wide when pointed at (or always when Windows does not hide scroll
/// bars), dragging, paging, and what a screen reader hears.</summary>
[Collection(WindowsCollection.Name)]
public class ThinScrollBarTests : IDisposable
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);
    private readonly Func<bool> savedReader = ScrollBarPreference.Reader;

    public ThinScrollBarTests() => ScrollBarPreference.Reader = () => true;      // scroll bars hide, unless a test says otherwise

    public void Dispose()
    {
        ScrollBarPreference.Reader = savedReader;
        GC.SuppressFinalize(this);
    }

    private static (Form Window, ThinScrollBar Bar) Shown(
        int maximum = 1000, int page = 250, int value = 0, int height = 200, ThemePalette? palette = null)
    {
        ThemePalette colours = palette ?? WindowsTheme.Of(dark: false, Accent);
        var window = new Form { BackColor = colours.Base, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(100, height + 40) };
        var bar = new ThinScrollBar
        {
            Palette = colours,
            Bounds = new Rectangle(20, 20, 16, height),
            Maximum = maximum,
            LargeChange = page,
            Value = value,
        };
        window.Controls.Add(bar);
        OffScreen.Shown(window);
        return (window, bar);
    }

    [Theory]
    [InlineData(96, 16, 3, 8, 24, 4, 2)]
    [InlineData(144, 24, 4, 12, 36, 6, 3)]
    [InlineData(192, 32, 6, 16, 48, 8, 4)]
    public void TheSizesAreLogical_MadeDeviceFromTheDpi(int dpi, int gutter, int rest, int wide, int minimum, int edge, int ends)
    {
        Assert.Equal(gutter, LogicalUnits.ToDevice(ThinScrollBar.LogicalGutter, dpi));
        Assert.Equal(rest, ThinScrollBar.ThumbAt(new Size(gutter, 1000), 1000, 100, 0, wide: false, dpi).Width);
        Assert.Equal(wide, ThinScrollBar.ThumbAt(new Size(gutter, 1000), 1000, 100, 0, wide: true, dpi).Width);
        Assert.Equal(minimum, ThinScrollBar.ThumbAt(new Size(gutter, 1000), 1_000_000, 10, 0, wide: false, dpi).Height);       // never shorter
        Assert.Equal(gutter - edge - rest, ThinScrollBar.ThumbAt(new Size(gutter, 1000), 1000, 100, 0, wide: false, dpi).Left);
        Assert.Equal(ends, ThinScrollBar.ThumbAt(new Size(gutter, 1000), 1000, 100, 0, wide: false, dpi).Top);
    }

    [Fact]
    public void TheThumb_IsAsLongAsTheShownPartIsOfTheWhole_AndRunsFromEndToEnd()
    {
        var gutter = new Size(16, 400);
        Rectangle first = ThinScrollBar.ThumbAt(gutter, 1000, 250, 0, wide: false, dpi: 96);
        Rectangle last = ThinScrollBar.ThumbAt(gutter, 1000, 250, 750, wide: false, dpi: 96);
        int track = ThinScrollBar.TrackLengthAt(400, 96);

        Assert.Equal(track / 4, first.Height);
        Assert.Equal(2, first.Top);
        Assert.Equal(400 - 2, last.Bottom);
        Assert.Equal(first.Height, last.Height);
    }

    [Fact]
    public void WithNothingToScroll_ThereIsNoThumb()
    {
        Assert.True(ThinScrollBar.ThumbAt(new Size(16, 400), 200, 200, 0, wide: false, dpi: 96).IsEmpty);
        Assert.True(ThinScrollBar.ThumbAt(new Size(16, 400), 100, 200, 0, wide: false, dpi: 96).IsEmpty);
        Assert.True(ThinScrollBar.ThumbAt(new Size(16, 400), 100, 0, 0, wide: false, dpi: 96).IsEmpty);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(123)]
    [InlineData(500)]
    [InlineData(749)]
    [InlineData(750)]
    public void TheThumbsPosition_AndTheValueItStandsFor_AreEachOthersInverse(int value)
    {
        var gutter = new Size(16, 400);
        Rectangle thumb = ThinScrollBar.ThumbAt(gutter, 1000, 250, value, wide: false, dpi: 96);

        int back = ThinScrollBar.ValueForThumbTop(thumb.Top, gutter, 1000, 250, dpi: 96);

        Assert.InRange(back, value - 3, value + 3);       // a pixel of the thumb is a few units of the content
    }

    [Fact]
    public void AtRest_TheThumbIsThin_AndNoTrackIsShown()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ThinScrollBar bar) = Shown(palette: palette);
        using (window)
        {
            using Bitmap picture = WidgetPictures.Of(bar);
            Rectangle thumb = ThinScrollBar.ThumbAt(bar.ClientSize, 1000, 250, 0, wide: false, bar.DeviceDpi);
            int middle = thumb.Top + (thumb.Height / 2);

            Assert.Equal(palette.ScrollThumb.ToArgb(), picture.GetPixel(thumb.Left + (thumb.Width / 2), middle).ToArgb());
            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(thumb.Left - 3, middle).ToArgb());                  // no wider than it is
            // and no track under it
            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(thumb.Left + (thumb.Width / 2), thumb.Bottom + 10).ToArgb());
        }
    }

    [Fact]
    public void UnderThePointer_TheThumbWidens_ShowsItsTrack_AndTakesTheHoverColour()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ThinScrollBar bar) = Shown(palette: palette);
        using (window)
        {
            bar.ShowAsPointedAt(true);
            using Bitmap picture = WidgetPictures.Of(bar);
            Rectangle thumb = ThinScrollBar.ThumbAt(bar.ClientSize, 1000, 250, 0, wide: true, bar.DeviceDpi);
            int middle = thumb.Top + (thumb.Height / 2);

            Assert.True(bar.Wide);
            Assert.Equal(palette.ScrollThumbHover.ToArgb(), picture.GetPixel(thumb.Left + (thumb.Width / 2), middle).ToArgb());
            // wide: 8 logical pixels
            Assert.Equal(palette.ScrollThumbHover.ToArgb(), picture.GetPixel(thumb.Left + 1, middle).ToArgb());
            // the track, below the thumb
            Assert.Equal(palette.Fill.ToArgb(), picture.GetPixel(thumb.Left + (thumb.Width / 2), thumb.Bottom + 10).ToArgb());
        }
    }

    [Fact]
    public void WhenWindowsDoesNotHideScrollBars_ItIsWideAtRest()
    {
        ScrollBarPreference.Reader = () => false;
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ThinScrollBar bar) = Shown(palette: palette);
        using (window)
        {
            Assert.True(bar.Wide);
            using Bitmap picture = WidgetPictures.Of(bar);
            Rectangle thumb = ThinScrollBar.ThumbAt(bar.ClientSize, 1000, 250, 0, wide: true, bar.DeviceDpi);

            Assert.Equal(palette.ScrollThumb.ToArgb(), picture.GetPixel(thumb.Left + (thumb.Width / 2), thumb.Top + (thumb.Height / 2)).ToArgb());
            Assert.Equal(palette.Fill.ToArgb(), picture.GetPixel(thumb.Left + 1, thumb.Bottom + 10).ToArgb());

            ScrollBarPreference.Reader = () => true;
            bar.ReadPreference();
            Assert.False(bar.Wide);
        }
    }

    [Fact]
    public void WithNothingToScroll_NothingIsDrawn()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ThinScrollBar bar) = Shown(maximum: 100, page: 100, palette: palette);
        using (window)
        {
            bar.ShowAsPointedAt(true);
            using Bitmap picture = WidgetPictures.Of(bar);

            Assert.False(bar.Scrollable);
            Assert.Equal(palette.Base.ToArgb(), picture.GetPixel(bar.Width - 8, bar.Height / 2).ToArgb());
        }
    }

    [Fact]
    public void TheValue_IsKeptWithinTheRange_AndSettingItIsNotThePersonsDoing()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            int raised = 0;
            bar.ValueChanged += (_, _) => raised++;

            bar.Value = 5000;
            Assert.Equal(750, bar.Value);

            bar.Value = -3;
            Assert.Equal(0, bar.Value);

            bar.Maximum = 600;
            bar.Value = 350;
            Assert.Equal(350, bar.Value);
            bar.Maximum = 400;
            Assert.Equal(150, bar.Value);       // the content got shorter: the value follows it back

            Assert.Equal(0, raised);
        }
    }

    [Fact]
    public void DraggingTheThumbToTheEnd_ShowsTheEnd_AndRaisesTheChange()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            int raised = 0;
            bar.ValueChanged += (_, _) => raised++;
            Rectangle thumb = ThinScrollBar.ThumbAt(bar.ClientSize, 1000, 250, 0, wide: false, bar.DeviceDpi);
            var grab = new Point(bar.Width - 2, thumb.Top + (thumb.Height / 2));       // anywhere in the gutter's width, on the thumb's rows

            WidgetPictures.Mouse(bar, MouseMessage.LeftDown, grab);
            Assert.True(bar.Wide, "wide while dragged");
            WidgetPictures.Mouse(bar, MouseMessage.Move, new Point(grab.X, grab.Y + 5000));
            WidgetPictures.Mouse(bar, MouseMessage.LeftUp, new Point(grab.X, grab.Y + 5000));

            Assert.Equal(750, bar.Value);
            Assert.True(raised >= 1);
        }
    }

    [Fact]
    public void DraggingKeepsTheGrab_SoTheThumbDoesNotJumpToThePointer()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            Rectangle thumb = ThinScrollBar.ThumbAt(bar.ClientSize, 1000, 250, 0, wide: false, bar.DeviceDpi);
            var grab = new Point(bar.Width - 2, thumb.Top + (thumb.Height - 2));       // near the thumb's bottom

            WidgetPictures.Mouse(bar, MouseMessage.LeftDown, grab);
            WidgetPictures.Mouse(bar, MouseMessage.Move, new Point(grab.X, grab.Y + 10));
            WidgetPictures.Mouse(bar, MouseMessage.LeftUp, new Point(grab.X, grab.Y + 10));

            Rectangle moved = ThinScrollBar.ThumbAt(bar.ClientSize, 1000, 250, bar.Value, wide: true, bar.DeviceDpi);
            Assert.InRange(moved.Top - thumb.Top, 8, 12);       // the thumb moved by what the pointer did
        }
    }

    [Fact]
    public void PressingTheTrackBelowTheThumb_PagesDown_AndAHeldPressRepeatsFromATimerThatEndsWithIt()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            int raised = 0;
            bar.ValueChanged += (_, _) => raised++;
            var below = new Point(bar.Width - 2, bar.Height - 10);

            WidgetPictures.Mouse(bar, MouseMessage.LeftDown, below);

            Assert.Equal(250, bar.Value);
            Assert.Equal(1, raised);
            Assert.True(bar.IsPaging);

            WidgetPictures.Mouse(bar, MouseMessage.LeftUp, below);

            Assert.False(bar.IsPaging);
        }
    }

    [Fact]
    public void PressingTheTrackAboveTheThumb_PagesUp()
    {
        (Form window, ThinScrollBar bar) = Shown(value: 600);
        using (window)
        {
            var above = new Point(bar.Width - 2, 3);

            WidgetPictures.Mouse(bar, MouseMessage.LeftDown, above);
            WidgetPictures.Mouse(bar, MouseMessage.LeftUp, above);

            Assert.Equal(350, bar.Value);
        }
    }

    [Fact]
    public void ItIsAScrollBar_WithAPercentageForItsValue_AndAThumbAndTwoPagesAsChildren()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            AccessibleObject accessible = bar.AccessibilityObject;

            Assert.Equal(AccessibleRole.ScrollBar, accessible.Role);
            Assert.Equal(TrayKey.Tray.Resources.Strings.Scroll_BarName, accessible.Name);
            Assert.Equal("0 %", accessible.Value);
            Assert.Equal(3, accessible.GetChildCount());
            Assert.Equal([AccessibleRole.PushButton, AccessibleRole.Indicator, AccessibleRole.PushButton],
                new[] { accessible.GetChild(0)!.Role, accessible.GetChild(1)!.Role, accessible.GetChild(2)!.Role });

            bar.Value = 750;

            Assert.Equal("100 %", accessible.Value);
        }
    }

    [Fact]
    public void ThePageParts_PageOnTheirDefaultAction_AndAreNamedInTheAppsLanguage()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            int raised = 0;
            bar.ValueChanged += (_, _) => raised++;
            AccessibleObject pageDown = bar.AccessibilityObject.GetChild(2)!;
            AccessibleObject pageUp = bar.AccessibilityObject.GetChild(0)!;

            pageDown.DoDefaultAction();
            Assert.Equal(250, bar.Value);

            pageUp.DoDefaultAction();
            Assert.Equal(0, bar.Value);

            Assert.Equal(2, raised);
            Assert.Equal(TrayKey.Tray.Resources.Strings.Scroll_PageDown, pageDown.Name);
            Assert.Equal(TrayKey.Tray.Resources.Strings.Scroll_PageUp, pageUp.Name);
            Assert.Equal(TrayKey.Tray.Resources.Strings.Scroll_Thumb, bar.AccessibilityObject.GetChild(1)!.Name);
            Assert.Equal(bar.AccessibilityObject, pageDown.Parent);
        }
    }

    [Fact]
    public void TheThumbsBounds_AreOnScreen_ForANarratorCursor()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            Rectangle thumb = bar.AccessibilityObject.GetChild(1)!.Bounds;

            Assert.Equal(bar.RectangleToScreen(new Rectangle(0, 0, 1, 1)).X, thumb.X);
            Assert.True(thumb.Height > 0);
            Assert.True(bar.AccessibilityObject.GetChild(2)!.Bounds.Top >= thumb.Bottom - 1);
        }
    }

    [Fact]
    public void ItTakesNoFocus()
    {
        (Form window, ThinScrollBar bar) = Shown();
        using (window)
        {
            Assert.False(bar.CanSelect);
            Assert.False(bar.TabStop);
        }
    }

    [Fact]
    public void ItRepaintsWhenThePaletteChanges()
    {
        (Form window, ThinScrollBar bar) = Shown(palette: WindowsTheme.Of(dark: false, Accent));
        using (window)
        {
            using Bitmap light = WidgetPictures.Of(bar);
            ThemePalette dark = WindowsTheme.Of(dark: true, Accent);
            window.BackColor = dark.Base;
            bar.Palette = dark;
            using Bitmap after = WidgetPictures.Of(bar);

            Assert.False(WidgetPictures.Same(light, after));
        }
    }

    [Fact]
    public void MakingAndDisposingBars_LeavesNoGdiObjectBehind_AndNoTimerRunning()
    {
        for (int i = 0; i < 20; i++)
        {
            using var warmUp = new ThinScrollBar { Maximum = 100, LargeChange = 10 };
        }

        int before = WidgetPictures.GdiObjects();
        for (int i = 0; i < 500; i++)
        {
            using var bar = new ThinScrollBar { Size = new Size(16, 200), Maximum = 100, LargeChange = 10 };
            _ = bar.AccessibilityObject.GetChildCount();
        }

        WidgetPictures.AssertNoneLeaked(before);
    }
}
