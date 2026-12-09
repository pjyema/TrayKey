// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Where keyboard focus is when the panel opens: on nothing a key press would act on, so Space opens no window by itself.</summary>
[Collection(WindowsCollection.Name)]
public class PanelKeyboardFocusTests
{
    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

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

    [Fact]
    public void ANewlyOpenedPanel_RestsItsFocusOnNothingThatActs()
    {
        using InfoPanel panel = ShownOffScreen();

        Assert.IsType<RestingFocus>(panel.ActiveControl);
    }

    [Fact]
    public void AfterTheGearWasUsed_ThePanelOpensAgainWithoutFocusOnIt()
    {
        using InfoPanel panel = ShownOffScreen();
        int asked = 0;
        panel.SettingsRequested += (_, _) => asked++;
        IconButton gear = Descendants(panel).OfType<IconButton>().Single();
        gear.Focus();
        Assert.Same(gear, panel.ActiveControl);

        panel.Hide();
        panel.ShowNearTray(new Point(-32000, -32000));

        Assert.IsType<RestingFocus>(panel.ActiveControl);
        Assert.False(gear.Focused);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void Tab_FromTheRestingFocus_GoesToTheFirstButton()
    {
        using InfoPanel panel = ShownOffScreen();

        panel.SelectNextControl(panel.ActiveControl, forward: true, tabStopOnly: true, nested: true, wrap: true);

        Assert.IsType<PinButton>(panel.ActiveControl);
    }
}
