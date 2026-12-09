// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The pin at the panel's top right: where it sits, what it says, what pressing it asks for, and that it can be made out.</summary>
[Collection(WindowsCollection.Name)]
public class PanelPinButtonTests
{
    /// <summary>Windows' own default blue, so the test does not depend on the accent of whoever runs it.</summary>
    private static readonly Color DefaultBlue = Color.FromArgb(0, 120, 212);

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    /// <summary>The panel shown the way the tray shows it, but invisible and off screen so nothing flashes on anyone's desktop.</summary>
    private static InfoPanel ShownOffScreen()
    {
        var panel = new InfoPanel
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
        };
        panel.Show();
        return panel;
    }

    private static PinButton PinOf(InfoPanel panel) => Descendants(panel).OfType<PinButton>().Single();

    private static KeyTile TileOf(InfoPanel panel) => Descendants(panel).OfType<KeyTile>().Single();

    /// <summary>Where a control is, in the panel's own client coordinates (so a nested layout does not matter).</summary>
    private static Rectangle InPanel(InfoPanel panel, Control control) => panel.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));

    [Fact]
    public void ThePin_IsAtTheTopRight_LevelWithTheTile_AndInLineWithTheGear()
    {
        using InfoPanel panel = ShownOffScreen();
        panel.ShowState(new PanelState { Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None) });

        Rectangle pin = InPanel(panel, PinOf(panel));
        Rectangle gear = InPanel(panel, Descendants(panel).OfType<IconButton>().Single());
        Rectangle tile = InPanel(panel, TileOf(panel));

        Assert.InRange(pin.Right, gear.Right - 1, gear.Right + 1);
        Assert.InRange(pin.Top, tile.Top - 1, tile.Top + 1);
        Assert.True(pin.Width >= panel.LogicalToDeviceUnits(32) && pin.Height >= panel.LogicalToDeviceUnits(32), "a 32 px target at least");
    }

    [Fact]
    public void PressingThePin_AsksToKeepThePanelOnTop_AndAgainToStop()
    {
        using InfoPanel panel = ShownOffScreen();
        var asked = new List<bool>();
        panel.PinToggled += (_, on) => asked.Add(on);
        PinButton pin = PinOf(panel);

        pin.AccessibilityObject.DoDefaultAction();      // what Narrator's toggle, and Space on the focused button, do
        Assert.Equal([true], asked);
        Assert.True(panel.Pinned, "the panel keeps itself on top at once");
        Assert.True(panel.TopMost);

        pin.AccessibilityObject.DoDefaultAction();
        Assert.Equal([true, false], asked);
        Assert.False(panel.Pinned);
        Assert.False(panel.TopMost);
    }

    [Fact]
    public void PinningFromTheMenu_ChecksThePin_WithoutAskingAgain()
    {
        using InfoPanel panel = ShownOffScreen();
        int asked = 0;
        panel.PinToggled += (_, _) => asked++;

        panel.Pinned = true;
        Assert.True(PinOf(panel).Checked);
        panel.Pinned = false;
        Assert.False(PinOf(panel).Checked);

        Assert.Equal(0, asked);
    }

    [Fact]
    public void ThePin_SaysWhatItDoes_AndWhetherItIsOn()
    {
        using InfoPanel panel = ShownOffScreen();
        PinButton pin = PinOf(panel);

        Assert.Equal("Keep on top", pin.AccessibleName);
        Assert.Equal("Keeps the panel over other windows until it is turned off", pin.AccessibleDescription);
        Assert.True(pin.TabStop);
        Assert.Equal("Keep on top", panel.PinToolTip);
        Assert.False(pin.AccessibilityObject.State.HasFlag(AccessibleStates.Checked));

        panel.Pinned = true;

        Assert.Equal("Stop keeping on top", panel.PinToolTip);
        Assert.True(pin.AccessibilityObject.State.HasFlag(AccessibleStates.Checked));
        Assert.Equal("Keep on top", pin.AccessibleName);      // the name is the same; whether it is on is its state
    }

    [Fact]
    public void ThePin_IsTheOutlineWhenOff_AndTheFillUnderTheOutlineWhenOn()
    {
        const string Outline = "";
        const string Fill = "";
        ThemePalette palette = WindowsTheme.Of(dark: false, DefaultBlue);

        using InfoPanel panel = ShownOffScreen();
        Assert.Equal(Typeface.Icons, PinOf(panel).Font.Name);

        Assert.Equal([Outline], PinButton.LayersFor(on: false, hovered: false, pressed: false, palette).Select(layer => layer.Glyph));
        foreach ((bool hovered, bool pressed) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            if (hovered || pressed)
            {
                Assert.Equal([Outline], PinButton.LayersFor(on: false, hovered, pressed, palette).Select(layer => layer.Glyph));
            }

            IconLayer[] layers = PinButton.LayersFor(on: true, hovered, pressed, palette);
            Assert.Equal([Fill, Outline], layers.Select(layer => layer.Glyph));
            Assert.Equal(layers[0].Colour, layers[1].Colour);
        }
    }

    public static TheoryData<bool, int, int, int> Accents() => new()
    {
        { false, 209, 52, 56 },
        { true, 209, 52, 56 },
        { false, 0, 120, 212 },
        { true, 0, 120, 212 },
        { false, 0, 0, 0 },
        { true, 0, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(Accents))]
    public void APinThatIsOn_StaysInTheAccent_UnderThePointer(bool dark, int red, int green, int blue)
    {
        ThemePalette palette = WindowsTheme.Of(dark, Color.FromArgb(red, green, blue));

        foreach (IconLayer layer in PinButton.LayersFor(on: true, hovered: false, pressed: false, palette))
        {
            Assert.Equal(palette.Accent, layer.Colour);
        }

        foreach ((bool pressed, Color fill) in new[] { (false, palette.FillHover), (true, palette.FillPressed) })
        {
            foreach (IconLayer layer in PinButton.LayersFor(on: true, hovered: true, pressed, palette))
            {
                Assert.True(ColourMath.Contrast(layer.Colour, fill) >= 3.0, $"{layer.Colour} on {fill} (pressed: {pressed})");
                Assert.NotEqual(palette.Text, layer.Colour);
                Assert.NotEqual(palette.HoverText, layer.Colour);
            }
        }
    }

    [Fact]
    public void APinThatIsOn_TakesTheHoverText_UnderThePointer_InHighContrast()
    {
        ThemePalette palette = WindowsTheme.HighContrastBlack;

        Assert.All(PinButton.LayersFor(on: true, hovered: false, pressed: false, palette), layer => Assert.Equal(palette.Accent, layer.Colour));
        Assert.All(PinButton.LayersFor(on: true, hovered: true, pressed: false, palette), layer => Assert.Equal(palette.HoverText, layer.Colour));
        Assert.All(PinButton.LayersFor(on: true, hovered: true, pressed: true, palette), layer => Assert.Equal(palette.HoverText, layer.Colour));
    }

    [Fact]
    public void AStaysOpenPanel_IsOnTop_WithoutTheHelpOfThePin()
    {
        using InfoPanel panel = ShownOffScreen();

        panel.StaysOpen = true;

        Assert.True(panel.TopMost);
        Assert.False(panel.Pinned);
        Assert.False(PinOf(panel).Checked, "the snapshots show the pin at rest");
    }

    public static TheoryData<string> Themes() => ["light", "dark", "high contrast"];

    [Theory]
    [MemberData(nameof(Themes))]
    public void ThePin_CanBeMadeOut_AtRestPinnedAndUnderThePointer_InEveryTheme(string theme)
    {
        ThemePalette palette = theme switch
        {
            "light" => WindowsTheme.Of(dark: false),
            "dark" => WindowsTheme.Of(dark: true),
            _ => WindowsTheme.HighContrastBlack,
        };
        const double GraphicalObject = 3.0;       // WCAG 1.4.11, non-text contrast

        Assert.True(ColourMath.Contrast(palette.Text, palette.Surface) >= GraphicalObject, "at rest, on the surface");
        Assert.True(ColourMath.Contrast(palette.Accent, palette.Surface) >= GraphicalObject, "pinned, on the surface");
        Assert.True(ColourMath.Contrast(palette.HoverText, palette.FillHover) >= GraphicalObject, "under the pointer");
        Assert.True(ColourMath.Contrast(palette.HoverText, palette.FillPressed) >= GraphicalObject, "while pressed");

        foreach ((bool pressed, Color fill) in new[] { (false, palette.FillHover), (true, palette.FillPressed) })
        {
            foreach (IconLayer layer in PinButton.LayersFor(on: true, hovered: true, pressed, palette))
            {
                Assert.True(ColourMath.Contrast(layer.Colour, fill) >= GraphicalObject, $"pinned and lit, on {fill} (pressed: {pressed})");
            }
        }
    }

    private static Bitmap Render(PinButton pin)
    {
        Size size = pin.GetPreferredSize(Size.Empty);
        pin.Size = size;
        var picture = new Bitmap(size.Width, size.Height);
        pin.DrawToBitmap(picture, new Rectangle(Point.Empty, size));
        return picture;
    }

    /// <summary>
    /// The pixels that differ from the plate behind the pin by more than <paramref name="threshold"/> in any channel: the ink,
    /// wherever it is drawn. 40 keeps every pixel a person can see; 120 keeps the solid core of a stroke, without the
    /// ClearType fringe, whose colour follows the pin's own and so differs between two colours.
    /// </summary>
    private static bool[,] InkOf(Bitmap picture, Color plate, int threshold)
    {
        var ink = new bool[picture.Width, picture.Height];
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x < picture.Width; x++)
            {
                Color pixel = picture.GetPixel(x, y);
                ink[x, y] = Math.Max(Math.Abs(pixel.R - plate.R), Math.Max(Math.Abs(pixel.G - plate.G), Math.Abs(pixel.B - plate.B))) > threshold;
            }
        }

        return ink;
    }

    private static (int Count, int Covered) Coverage(bool[,] wanted, bool[,] drawn, Rectangle within)
    {
        int count = 0;
        int covered = 0;
        for (int y = within.Top; y < within.Bottom; y++)
        {
            for (int x = within.Left; x < within.Right; x++)
            {
                if (wanted[x, y])
                {
                    count++;
                    if (drawn[x, y])
                    {
                        covered++;
                    }
                }
            }
        }

        return (count, covered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePinnedPin_HasItsNeedle_AtRestAndUnderThePointer(bool dark)
    {
        ThemePalette palette = WindowsTheme.Of(dark, DefaultBlue);
        using var pin = new PinButton { Palette = palette };
        Bitmap outlinePin = Render(pin);
        bool[,] outline = InkOf(outlinePin, palette.Surface, threshold: 120);
        outlinePin.Dispose();
        var lowerLeft = new Rectangle(0, pin.Height / 2, pin.Width / 2, pin.Height - (pin.Height / 2));
        var whole = new Rectangle(Point.Empty, pin.Size);
        Assert.True(Coverage(outline, outline, lowerLeft).Count > 0, "the off pin has ink where its needle is");

        pin.Checked = true;
        foreach ((bool hovered, bool pressed, Color plate, string state) in new[]
        {
            (false, false, palette.Surface, "at rest"),
            (true, false, palette.FillHover, "under the pointer"),
            (true, true, palette.FillPressed, "pressed"),
        })
        {
            pin.ShowAsPointedAt(hovered, pressed);
            using Bitmap picture = Render(pin);
            bool[,] on = InkOf(picture, plate, threshold: 40);

            (int count, int covered) = Coverage(outline, on, whole);
            Assert.True(covered >= 0.9 * count, $"the pin that is on, {state}, covers {covered} of the outline's {count} inked pixels");
            (count, covered) = Coverage(outline, on, lowerLeft);
            Assert.True(covered >= 0.9 * count, $"the pin that is on, {state}, has its needle: {covered} of {count} pixels in the lower left");
        }
    }

    [Fact]
    public void TheKeyAndItsCertainty_NeverRunUnderThePin()
    {
        using InfoPanel panel = ShownOffScreen();
        PinButton pin = PinOf(panel);

        foreach (KeyNotationStyle notation in Enum.GetValues<KeyNotationStyle>())
        {
            foreach ((string name, PanelState state) in SnapshotRunner.States())
            {
                panel.ShowState(state with { Notation = notation });
                panel.LayOutPending();

                Rectangle pinBox = InPanel(panel, pin);
                KeyNameLabel key = Descendants(panel).OfType<KeyNameLabel>().Single();
                foreach (Label label in key.Parent!.Controls.OfType<Label>().Where(label => label.Visible))
                {
                    Rectangle box = InPanel(panel, label);
                    Assert.True(box.Right <= pinBox.Left,
                        $"'{label.Text}' ends at {box.Right}, the pin starts at {pinBox.Left} ({name}, {notation})");
                }
            }
        }
    }
}
