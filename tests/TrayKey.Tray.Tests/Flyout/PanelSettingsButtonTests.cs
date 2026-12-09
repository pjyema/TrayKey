// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>The gear at the right of the panel's footer: it asks for Settings, it is always there, and it can be made out.</summary>
[Collection(WindowsCollection.Name)]
public class PanelSettingsButtonTests
{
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

    private static IconButton GearOf(InfoPanel panel) => Descendants(panel).OfType<IconButton>().Single();

    [Fact]
    public void ThePanel_HasASettingsButton_ThatAsksForTheSettings()
    {
        using InfoPanel panel = ShownOffScreen();
        int asked = 0;
        panel.SettingsRequested += (_, _) => asked++;
        IconButton gear = GearOf(panel);

        Assert.Equal("Settings", gear.AccessibleName);
        Assert.Equal("Opens the settings window", gear.AccessibleDescription);
        Assert.True(gear.TabStop);

        gear.PerformClick();          // what a click, or Space or Enter on the focused button, does

        Assert.Equal(1, asked);
    }

    [Fact]
    public void TheGear_DrawsTheGlyphOfTheIconFont()
    {
        using InfoPanel panel = ShownOffScreen();

        Assert.Equal("", GearOf(panel).Text);
        Assert.Equal(Typeface.Icons, GearOf(panel).Font.Name);
    }

    [Fact]
    public void TheGear_IsThereInEveryState_IdleIncluded_SoSettingsIsAlwaysOneClickAway()
    {
        using InfoPanel panel = ShownOffScreen();
        var listening = new CaptureStatus(true, "Speakers", CaptureProblem.None);

        foreach (PanelState state in new[]
        {
            new PanelState(),
            new PanelState { Capture = listening },
            new PanelState { Capture = new CaptureStatus(false, null, CaptureProblem.NoUsableDevice) },
            new PanelState { Capture = listening, Paused = true },
        })
        {
            panel.ShowState(state);
            panel.LayOutPending();

            IconButton gear = GearOf(panel);
            Assert.True(gear.Visible);
            Assert.True(gear.Width >= gear.LogicalToDeviceUnits(32) && gear.Height >= gear.LogicalToDeviceUnits(32), "a 32 px target at least");
        }
    }

    [Fact]
    public void ALongStatusLine_WrapsBesideTheGear_InsteadOfRunningUnderIt()
    {
        using InfoPanel panel = ShownOffScreen();
        panel.ShowState(new PanelState { Capture = new CaptureStatus(true, "Speakers (" + new string('x', 120) + ")", CaptureProblem.None) });
        panel.LayOutPending();

        IconButton gear = GearOf(panel);
        Label status = Descendants(panel).OfType<Label>().Single(label => label.Text.StartsWith("Listening to Speakers", StringComparison.Ordinal));

        Assert.Same(gear.Parent, status.Parent);                        // the same footer row
        Assert.True(status.Right <= gear.Left, $"the status ends at {status.Right}, the gear starts at {gear.Left}");
        Assert.True(status.Height > status.Font.Height, "a long line wraps");
    }

    public static TheoryData<string> Themes() => ["light", "dark", "high contrast"];

    [Theory]
    [MemberData(nameof(Themes))]
    public void TheGlyph_CanBeMadeOut_OnTheSurfaceAndUnderThePointer_InEveryTheme(string theme)
    {
        ThemePalette palette = theme switch
        {
            "light" => WindowsTheme.Of(dark: false),
            "dark" => WindowsTheme.Of(dark: true),
            _ => WindowsTheme.HighContrastBlack,
        };
        const double GraphicalObject = 3.0;       // WCAG 1.4.11, non-text contrast

        Assert.True(ColourMath.Contrast(palette.Text, palette.Surface) >= GraphicalObject, "at rest, on the surface");
        Assert.True(ColourMath.Contrast(palette.HoverText, palette.FillHover) >= GraphicalObject, "under the pointer");
        Assert.True(ColourMath.Contrast(palette.HoverText, palette.FillPressed) >= GraphicalObject, "while pressed");
    }
}
