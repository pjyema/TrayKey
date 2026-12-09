// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The welcome's other pages, made of the same parts as Settings: Windows 11's buttons, a card of rows with a drop-down and a switch, and
/// a right column on page 3 whose text starts at one place whether or not it has a link in it.</summary>
[Collection(WindowsCollection.Name)]
public class WelcomePagesTests
{
    private static readonly Hotkey CopyKey = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.C);

    private static WelcomeWindow Shown(bool copyShortcut = true, TraySettings? settings = null) =>
        OffScreen.Shown(new WelcomeWindow(new WelcomeFacts(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, copyShortcut ? CopyKey : null),
            settings ?? new TraySettings(), startWithWindows: false, windowsLanguage: () => UiLanguage.English));

    private static IEnumerable<T> All<T>(Control root)
        where T : Control =>
        TextWalk.Descendants(root).OfType<T>();

    /// <summary>The first column of a control's picture that is not its background: where its text starts.</summary>
    private static int InkLeft(Control control)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new Rectangle(0, 0, control.Width, control.Height));
        Color background = bitmap.GetPixel(bitmap.Width - 1, 1);
        for (int x = 0; x < bitmap.Width; x++)
        {
            for (int y = 0; y < bitmap.Height; y++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                if (Math.Abs(pixel.R - background.R) + Math.Abs(pixel.G - background.G) + Math.Abs(pixel.B - background.B) > 150)
                {
                    return x;
                }
            }
        }

        return -1;
    }

    [Fact]
    public void TheFootersButtons_AreWindows11sButtons_NextIsTheAccentOne_AndCloseIsPlain()
    {
        using WelcomeWindow window = Shown();

        FluentButton next = All<FluentButton>(window).Single(button => button.Text == "Next");
        FluentButton close = All<FluentButton>(window).Single(button => button.Text == "Close");

        Assert.Equal(FluentButtonKind.Accent, next.Kind);
        Assert.Equal(FluentButtonKind.Standard, close.Kind);
        Assert.Equal(WindowsTheme.Palette, next.Palette);
        Assert.Equal(WindowsTheme.Palette, close.Palette);
        Assert.Equal(window.LogicalToDeviceUnits(FluentButton.LogicalHeight), next.Height);
    }

    [Fact]
    public void ThePageTwoButton_IsAWindows11Button_AndTheWindowHasNoPlainButtonLeft()
    {
        using WelcomeWindow window = Shown();

        Assert.Single(All<FluentButton>(window), button => button.Text == "Open taskbar settings");
        Assert.DoesNotContain(All<Button>(window), button => button is not FluentButton && button is not IconButton);
    }

    [Fact]
    public void PageFour_IsACardOfTwoRows_ADropDownForTheNotationAndASwitchForStartingWithWindows_EachNamedByItsRow()
    {
        using WelcomeWindow window = Shown();
        window.GoTo(3);

        Card card = All<Card>(window.CurrentPage).Single();
        SettingRow[] rows = [.. card.Controls.OfType<SettingRow>()];

        Assert.Equal(["Write keys as", "Start with Windows"], rows.Select(row => row.AccessibleName));
        Assert.IsType<ChoiceBox>(rows[0].Control);
        Assert.IsType<ToggleSwitch>(rows[1].Control);
        Assert.Equal("Write keys as", rows[0].Control.AccessibleName);
        Assert.Equal("Start with Windows", rows[1].Control.AccessibleName);
        Assert.Empty(All<RadioButton>(window));
        Assert.Equal(window.LogicalToDeviceUnits(512), card.Width);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("qps-ploc")]
    public void PageFoursCard_IsAsTallAsItsRows_AndTheRowsAreWhole_InEveryLanguage(string tag)
    {
        using (LanguageScope.Use(UiLanguage.ForTools(tag)!))
        {
            using WelcomeWindow window = Shown();
            window.GoTo(3);
            Card card = All<Card>(window.CurrentPage).Single();
            SettingRow[] rows = [.. card.Controls.OfType<SettingRow>()];

            int stroke = Card.StrokeAt(window.DeviceDpi);
            Assert.Equal(card.GetPreferredSize(new Size(card.Width, 0)).Height, card.Height);
            Assert.True(rows[^1].Bottom + stroke <= card.Height, $"{tag}: the last row ends at {rows[^1].Bottom} in a card {card.Height} px tall");
            Assert.True(card.Bottom <= window.CurrentPage.ClientSize.Height, $"{tag}: the card runs past its page");
        }
    }

    [Fact]
    public void ThePageDots_AreThereAtTheFootsLeft_AndTheFilledOneIsThePageShown_InTheAccent()
    {
        using WelcomeWindow window = Shown();
        PageDots dots = All<PageDots>(window).Single();

        Assert.True(dots.Width > 0 && dots.Height > 0, $"the dots measure {dots.Size}");
        Assert.Equal(dots.GetPreferredSize(Size.Empty), dots.Size);

        for (int page = 0; page < WelcomeContent.PageCount; page++)
        {
            window.GoTo(page);
            using var bitmap = new Bitmap(dots.Width, dots.Height);
            dots.DrawToBitmap(bitmap, new Rectangle(0, 0, dots.Width, dots.Height));
            int dot = window.LogicalToDeviceUnits(8);
            int step = dot + window.LogicalToDeviceUnits(8);
            Color[] centres = [.. Enumerable.Range(0, WelcomeContent.PageCount)
                .Select(index => bitmap.GetPixel((index * step) + (dot / 2), dots.Height / 2))];

            Assert.Equal(WindowsTheme.Palette.Accent.ToArgb(), centres[page].ToArgb());
            Assert.All(centres.Where((_, index) => index != page), centre => Assert.NotEqual(WindowsTheme.Palette.Accent.ToArgb(), centre.ToArgb()));
        }
    }

    [Fact]
    public void PageFoursParts_TakeThePalette()
    {
        using WelcomeWindow window = Shown();

        Assert.Equal(WindowsTheme.Palette, All<Card>(window).Single().Palette);
        Assert.All(All<ChoiceBox>(window), box => Assert.Equal(WindowsTheme.Palette, box.Palette));
        Assert.Equal(WindowsTheme.Palette, All<ToggleSwitch>(window).Single().Palette);
    }

    [Fact]
    public void OnPageThree_EveryControlOfTheRightColumn_StartsAtTheSameLeft()
    {
        using WelcomeWindow window = Shown(copyShortcut: false);
        window.GoTo(2);

        int[] lefts = [.. All<LinkLabel>(window.CurrentPage).Where(label => label.Visible && label.Text.Length > 0).Select(label => label.Left)];

        Assert.True(lefts.Length >= 5, "the rows are there");
        Assert.Single(lefts.Distinct());
    }

    [Fact]
    public void OnPageThree_TheTextOfARowWithALink_StartsWhereTheTextOfARowWithoutOneDoes()
    {
        using WelcomeWindow withLink = Shown(copyShortcut: false);
        using WelcomeWindow without = Shown(copyShortcut: true);
        withLink.GoTo(2);
        without.GoTo(2);

        // The same words, so the same first letter: the last row says "Copy the key and BPM" with a link after it, or without one.
        LinkLabel linked = All<LinkLabel>(withLink.CurrentPage)
            .Single(label => label.Visible && label.Text.StartsWith("Copy the key and BPM.", StringComparison.Ordinal));
        LinkLabel plain = All<LinkLabel>(without.CurrentPage).Single(label => label.Visible && label.Text == "Copy the key and BPM");

        Assert.Single(linked.Links);
        Assert.DoesNotContain(plain.Links.Cast<LinkLabel.Link>(), link => link.Length > 0);
        Assert.Equal(InkLeft(plain), InkLeft(linked));
    }
}
