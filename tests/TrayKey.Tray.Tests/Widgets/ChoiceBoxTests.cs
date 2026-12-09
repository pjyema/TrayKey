// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>The drop-down list: a combo box for the keyboard, Narrator and the list Windows draws, painted closed in Windows 11's look,
/// and deaf to the mouse wheel while closed so that the wheel scrolls the page.</summary>
[Collection(WindowsCollection.Name)]
public partial class ChoiceBoxTests
{
    private static readonly Color Accent = Color.FromArgb(0, 120, 212);
    private const int WmMouseWheel = 0x020A;
    private const int CbSetCurSel = 0x014E;
    private const int CbShowDropDown = 0x014F;
    private const int WmMouseMove = 0x0200;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct ComboBoxInfo
    {
        public int Size;
        public int ItemLeft;
        public int ItemTop;
        public int ItemRight;
        public int ItemBottom;
        public int ButtonLeft;
        public int ButtonTop;
        public int ButtonRight;
        public int ButtonBottom;
        public int ButtonState;
        public IntPtr Combo;
        public IntPtr Edit;
        public IntPtr List;
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetComboBoxInfo(IntPtr combo, ref ComboBoxInfo info);

    /// <summary>What Windows does to an open list as the pointer passes over an entry: the entry becomes the list's current one, and nothing
    /// is said (no <c>SelectedIndexChanged</c>). Sent to a closed box it does the same.</summary>
    private static void WindowsMovesTheSelectionTo(ChoiceBox box, int index) => _ = SendMessage(box.Handle, CbSetCurSel, index, IntPtr.Zero);

    private static (Form Window, ChoiceBox Box) Shown(ThemePalette? palette = null)
    {
        ThemePalette colours = palette ?? WindowsTheme.Of(dark: false, Accent);
        var window = new Form { BackColor = colours.Card, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(320, 160) };
        var box = new ChoiceBox { Palette = colours, Location = new Point(20, 20), AccessibleName = "Key notation" };
        box.Items.AddRange(["Musical", "Camelot", "Open Key"]);
        box.SelectedIndex = 0;
        window.Controls.Add(box);
        OffScreen.Shown(window);
        return (window, box);
    }

    [Fact]
    public void ItIsADropDownList_NotAnEditBox()
    {
        (Form window, ChoiceBox box) = Shown();
        using (window)
        {
            Assert.Equal(ComboBoxStyle.DropDownList, box.DropDownStyle);
            Assert.Equal(DrawMode.OwnerDrawFixed, box.DrawMode);
        }
    }

    [Fact]
    public void TheArrowKeys_AndLetters_ChooseAsTheSystemsOwnListDoes()
    {
        (Form window, ChoiceBox box) = Shown();
        using (window)
        {
            box.Focus();

            WidgetPictures.Tap(box, Keys.Down);
            Assert.Equal(1, box.SelectedIndex);

            WidgetPictures.Tap(box, Keys.Up);
            Assert.Equal(0, box.SelectedIndex);

            _ = SendMessage(box.Handle, 0x0102, (IntPtr)'o', IntPtr.Zero);       // WM_CHAR: the letter chooses the entry that starts with it
            Assert.Equal(2, box.SelectedIndex);
        }
    }

    [Fact]
    public void NarratorHearsTheNameAndTheValue_AsAComboBox()
    {
        (Form window, ChoiceBox box) = Shown();
        using (window)
        {
            Assert.Equal(AccessibleRole.ComboBox, box.AccessibilityObject.Role);
            Assert.Equal("Key notation", box.AccessibilityObject.Name);
            Assert.Equal("Musical", box.AccessibilityObject.Value);

            box.SelectedIndex = 2;

            Assert.Equal("Open Key", box.AccessibilityObject.Value);
        }
    }

    [Theory]
    [InlineData(96, 32, 12)]
    [InlineData(144, 48, 18)]
    [InlineData(192, 64, 24)]
    public void TheClosedBoxIs32LogicalPixelsHigh_WithTwelveOfPadding_AtEveryDpi(int dpi, int height, int padding)
    {
        Assert.Equal(height, ChoiceBox.HeightAt(dpi));
        Assert.Equal(padding, ChoiceBox.PaddingAt(dpi));
    }

    [Fact]
    public void TheBoxMeasuresWhatTheDesignAsksForAtTheScreensDpi()
    {
        (Form window, ChoiceBox box) = Shown();
        using (window)
        {
            Assert.Equal(ChoiceBox.HeightAt(box.DeviceDpi), box.Height);
        }
    }

    [Fact]
    public void TheClosedBoxIsPaintedFromThePalette_RoundedOnWhatItSitsOn()
    {
        ThemePalette palette = WindowsTheme.Of(dark: true, Accent);
        (Form window, ChoiceBox box) = Shown(palette);
        using (window)
        {
            using Bitmap picture = WidgetPictures.Of(box);

            Assert.Equal(palette.Card.ToArgb(), picture.GetPixel(0, 0).ToArgb());                                    // the corner is not the box's
            Assert.Equal(palette.Border.ToArgb(), picture.GetPixel(box.Width / 2, 0).ToArgb());                      // the border along the top
            // the fill inside, below the text
            Assert.Equal(palette.Fill.ToArgb(), picture.GetPixel(box.Width / 2, box.Height - 4).ToArgb());
        }
    }

    [Fact]
    public void TheChosenTextAndAChevronAreDrawn_InTheTextAndMutedColours()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ChoiceBox box) = Shown(palette);
        using (window)
        {
            using Bitmap picture = WidgetPictures.Of(box);
            int pad = ChoiceBox.PaddingAt(box.DeviceDpi);

            // text is anti-aliased, so no pixel need be exactly the text colour: the nearest one in the area must be close to it
            int Distance(Rectangle area, Color colour)
            {
                int best = int.MaxValue;
                for (int y = area.Top; y < area.Bottom; y++)
                {
                    for (int x = area.Left; x < area.Right; x++)
                    {
                        Color pixel = picture.GetPixel(x, y);
                        best = Math.Min(best, Math.Abs(pixel.R - colour.R) + Math.Abs(pixel.G - colour.G) + Math.Abs(pixel.B - colour.B));
                    }
                }

                return best;
            }

            Assert.True(Distance(new Rectangle(pad, 4, box.Width / 2, box.Height - 8), palette.Text) <= 30, "the chosen text");
            // a chevron is two thin diagonals, so none of its pixels is fully covered: some pixels must be well away from the fill,
            // towards the muted colour
            int inked = 0;
            for (int y = 4; y < box.Height - 4; y++)
            {
                for (int x = box.Width - (3 * pad); x < box.Width - 4; x++)
                {
                    inked += Math.Abs(picture.GetPixel(x, y).R - palette.Fill.R) >= 40 ? 1 : 0;
                }
            }

            Assert.True(inked >= 4, $"the chevron: {inked} pixels away from the fill");

            box.SelectedIndex = 1;
            using Bitmap other = WidgetPictures.Of(box);
            Assert.False(WidgetPictures.Same(picture, other), "another choice, another picture");
        }
    }

    [Fact]
    public void UnderThePointer_TheBoxIsLighter()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ChoiceBox box) = Shown(palette);
        using (window)
        {
            box.ShowAsPointedAt(hovered: true);
            using Bitmap picture = WidgetPictures.Of(box);

            Assert.Equal(palette.FillHover.ToArgb(), picture.GetPixel(box.Width / 2, box.Height - 4).ToArgb());
        }
    }

    [Fact]
    public void WhenItIsDisabled_TheTextIsFainter()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ChoiceBox box) = Shown(palette);
        using (window)
        {
            using Bitmap enabled = WidgetPictures.Of(box);
            box.Enabled = false;
            using Bitmap disabled = WidgetPictures.Of(box);

            Assert.False(WidgetPictures.Same(enabled, disabled));
            Assert.NotEqual(enabled.GetPixel(box.Width / 2, 0).ToArgb(), disabled.GetPixel(box.Width / 2, 0).ToArgb());      // the border faded
        }
    }

    [Fact]
    public void ItRepaintsWhenThePaletteChanges_AndTheListTakesItsColours()
    {
        (Form window, ChoiceBox box) = Shown(WindowsTheme.Of(dark: false, Accent));
        using (window)
        {
            using Bitmap light = WidgetPictures.Of(box);
            ThemePalette dark = WindowsTheme.Of(dark: true, Accent);
            window.BackColor = dark.Card;
            box.Palette = dark;
            using Bitmap after = WidgetPictures.Of(box);

            Assert.False(WidgetPictures.Same(light, after));
            Assert.Equal(dark.Fill, box.BackColor);        // what Windows paints the open list's background with
            Assert.Equal(dark.Text, box.ForeColor);
        }
    }

    [Fact]
    public void TheMouseWheelOverAClosedBox_LeavesTheChoiceAlone()
    {
        (Form window, ChoiceBox box) = Shown();
        using (window)
        {
            box.Focus();
            int delta = -120 << 16;       // one notch down; the position is not read

            _ = SendMessage(box.Handle, WmMouseWheel, (IntPtr)delta, IntPtr.Zero);

            Assert.Equal(0, box.SelectedIndex);
        }
    }

    [Fact]
    public void AListEntry_IsDrawnFromThePalette_TheChosenOneWithAnAccentBar_TheHotOneLighter()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ChoiceBox box) = Shown(palette);
        using (window)
        {
            var bounds = new Rectangle(0, 0, 200, ChoiceBox.HeightAt(box.DeviceDpi));
            using var plain = new Bitmap(bounds.Width, bounds.Height);
            using var chosen = new Bitmap(bounds.Width, bounds.Height);
            using var hot = new Bitmap(bounds.Width, bounds.Height);
            using (Graphics g = Graphics.FromImage(plain))
            {
                box.DrawListItem(g, bounds, 1, hot: false);
            }

            using (Graphics g = Graphics.FromImage(chosen))
            {
                box.DrawListItem(g, bounds, 0, hot: false);
            }

            using (Graphics g = Graphics.FromImage(hot))
            {
                box.DrawListItem(g, bounds, 1, hot: true);
            }

            Assert.Equal(palette.Fill.ToArgb(), plain.GetPixel(bounds.Width - 2, 1).ToArgb());
            Assert.Equal(palette.FillHover.ToArgb(), hot.GetPixel(bounds.Width - 2, 1).ToArgb());
            Assert.Equal(palette.Accent.ToArgb(), chosen.GetPixel(2, bounds.Height / 2).ToArgb());
            Assert.NotEqual(palette.Accent.ToArgb(), plain.GetPixel(2, bounds.Height / 2).ToArgb());
        }
    }

    [Fact]
    public void WhenWindowsMovesTheSelectionUnderThePointer_TheChoiceInForceStaysMarked()
    {
        (Form window, ChoiceBox box) = Shown();
        using (window)
        {
            int changes = 0;
            box.SelectedIndexChanged += (_, _) => changes++;

            WindowsMovesTheSelectionTo(box, 2);

            Assert.Equal(2, box.SelectedIndex);       // the platform's behaviour, which is why SelectedIndex cannot be what is marked
            Assert.Equal(0, changes);                 // and it says nothing about it
            Assert.Equal(0, box.MarkedIndex);
        }
    }

    [Fact]
    public void AChoiceMadeInCodeOrWithTheKeyboard_IsTheOneMarked()
    {
        (Form window, ChoiceBox box) = Shown();
        using (window)
        {
            Assert.Equal(0, box.MarkedIndex);

            box.SelectedIndex = 2;
            Assert.Equal(2, box.MarkedIndex);

            box.Focus();
            WidgetPictures.Tap(box, Keys.Up);
            Assert.Equal(1, box.SelectedIndex);
            Assert.Equal(1, box.MarkedIndex);
        }
    }

    [Fact]
    public void AnEntryUnderThePointerIsLighter_ButOnlyTheChoiceInForceHasTheBar()
    {
        ThemePalette palette = WindowsTheme.Of(dark: false, Accent);
        (Form window, ChoiceBox box) = Shown(palette);
        using (window)
        {
            WindowsMovesTheSelectionTo(box, 2);
            var bounds = new Rectangle(0, 0, 200, ChoiceBox.HeightAt(box.DeviceDpi));
            using var underPointer = new Bitmap(bounds.Width, bounds.Height);
            using var inForce = new Bitmap(bounds.Width, bounds.Height);
            using (Graphics g = Graphics.FromImage(underPointer))
            {
                box.DrawListItem(g, bounds, 2, hot: true);
            }

            using (Graphics g = Graphics.FromImage(inForce))
            {
                box.DrawListItem(g, bounds, 0, hot: false);
            }

            Assert.Equal(palette.FillHover.ToArgb(), underPointer.GetPixel(bounds.Width - 2, 1).ToArgb());
            Assert.NotEqual(palette.Accent.ToArgb(), underPointer.GetPixel(2, bounds.Height / 2).ToArgb());
            Assert.Equal(palette.Accent.ToArgb(), inForce.GetPixel(2, bounds.Height / 2).ToArgb());
        }
    }

    /// <summary>Moves the person's own pointer to the corner of the screen while a test opens a real list, so that it is not over the list
    /// (a pointer over an entry as the list opens moves the selection as the test's own does), and puts it back.</summary>
    private sealed class ParkedPointer : IDisposable
    {
        private readonly Point before = Cursor.Position;

        public ParkedPointer() => Cursor.Position = new Point(Screen.PrimaryScreen!.Bounds.Right - 2, Screen.PrimaryScreen.Bounds.Bottom - 2);

        public void Dispose() => Cursor.Position = before;
    }

    [Fact]
    public void AnOpenListWithThePointerOverAnotherEntry_StillMarksTheChoiceInForce_AndClosingPutsItBack()
    {
        (Form window, ChoiceBox box) = Shown();
        using var parked = new ParkedPointer();
        using (window)
        {
            box.Focus();
            box.DroppedDown = true;
            Assert.SkipUnless(box.DroppedDown, "this session would not drop the list (no foreground window)");
            try
            {
                var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
                Assert.True(GetComboBoxInfo(box.Handle, ref info));
                int row = (2 * box.ItemHeight) + (box.ItemHeight / 2);
                _ = PostMessage(info.List, WmMouseMove, IntPtr.Zero, (row << 16) | 20);
                Application.DoEvents();
                Thread.Sleep(100);
                Application.DoEvents();

                // A list that closed by itself (this window is never the foreground one) takes the entry it was on, as Windows does:
                // that is not what is tested.
                Assert.SkipUnless(box.DroppedDown, "the list closed by itself before the check");
                Assert.Equal(0, box.MarkedIndex);
            }
            finally
            {
                _ = PostMessage(box.Handle, CbShowDropDown, IntPtr.Zero, IntPtr.Zero);
                Application.DoEvents();
                Thread.Sleep(100);
                Application.DoEvents();
            }

            Assert.False(box.DroppedDown);
            Assert.Equal(0, box.SelectedIndex);
            Assert.Equal(0, box.MarkedIndex);
        }
    }

    [Fact]
    public void ClickingAnEntryOfTheOpenList_MakesItTheChoiceInForce()
    {
        (Form window, ChoiceBox box) = Shown();
        using var parked = new ParkedPointer();
        using (window)
        {
            box.Focus();
            box.DroppedDown = true;
            Assert.SkipUnless(box.DroppedDown, "this session would not drop the list (no foreground window)");
            var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
            Assert.True(GetComboBoxInfo(box.Handle, ref info));
            nint at = (nint)(((2 * box.ItemHeight) + (box.ItemHeight / 2)) << 16 | 20);

            _ = PostMessage(info.List, WmMouseMove, IntPtr.Zero, at);
            _ = PostMessage(info.List, WmLButtonDown, 1, at);
            _ = PostMessage(info.List, WmLButtonUp, IntPtr.Zero, at);
            for (int wait = 0; wait < 20 && box.DroppedDown; wait++)
            {
                Application.DoEvents();
                Thread.Sleep(50);
            }

            Assert.Equal(2, box.SelectedIndex);
            Assert.Equal(2, box.MarkedIndex);
        }
    }

    [Fact]
    public void MakingAndDisposingBoxes_LeavesNoGdiObjectBehind()
    {
        for (int i = 0; i < 20; i++)
        {
            using var warmUp = new ChoiceBox();
        }

        int before = WidgetPictures.GdiObjects();
        for (int i = 0; i < 500; i++)
        {
            using var box = new ChoiceBox();
            box.Items.Add("x");
        }

        WidgetPictures.AssertNoneLeaked(before);
    }
}
