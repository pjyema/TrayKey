// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The panel is built once, so when Windows changes the DPI it is in (a resolution or scale change while the app runs, a monitor of another
/// scale) it has to follow: the fonts a control keeps for itself scale, the layout is made again from the state it last had, and a hidden panel
/// does that as it opens. A test cannot make Windows change a window's DPI, so it asks the panel to follow a factor.
/// </summary>
[Collection(WindowsCollection.Name)]
public class PanelDpiTests
{
    private static PanelState Playing(string key) => new()
    {
        Reading = new ListeningReading(
            ListeningState.Listening,
            new KeyEstimate(KeyNotation.Parse(key), 0.9, 0.95, true, 15),
            null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero),
    };

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private static string[] AccessibleNames(Control root) => [.. Descendants(root).Select(control => control.AccessibleName).OfType<string>()];

    [Fact]
    public void AVisiblePanel_IsLaidOutAgain_WithTheStateItHad()
    {
        using InfoPanel panel = OffScreen.Panel();
        panel.ShowState(Playing("A minor"));
        int before = panel.LayoutCount;

        panel.FollowDpi(2f);

        Assert.True(panel.LayoutCount > before, "the panel did not lay itself out again");
        Assert.Contains("Key code Am", AccessibleNames(panel));
    }

    [Fact]
    public void AHiddenPanel_KeepsItsStateForTheNextTimeItOpens_AndLaysNothingOutNow()
    {
        using var panel = new InfoPanel();
        panel.ShowState(Playing("A minor"));
        panel.LayOutPending();
        panel.ShowState(Playing("C major"));      // came while it was hidden, and not laid out yet
        int before = panel.LayoutCount;

        panel.FollowDpi(2f);

        Assert.Equal(before, panel.LayoutCount);
        Assert.DoesNotContain("Key code C", AccessibleNames(panel));
        panel.LayOutPending();
        Assert.Contains("Key code C", AccessibleNames(panel));
    }

    [Fact]
    public void AHiddenPanel_WithNothingNewHandedToIt_StillLaysOutWhatItLastShowedWhenItOpens()
    {
        using var panel = new InfoPanel();
        panel.ShowState(Playing("A minor"));
        panel.LayOutPending();

        panel.FollowDpi(0.5f);
        panel.LayOutPending();

        Assert.Contains("Key code Am", AccessibleNames(panel));
    }

    [Fact]
    public void TheKeyLabel_GoesOnAtTheNewSize_WhenItChangesBetweenAKeyAndAMessage()
    {
        using InfoPanel panel = OffScreen.Panel();
        panel.ShowState(Playing("A minor"));
        KeyNameLabel label = Descendants(panel).OfType<KeyNameLabel>().Single();
        float keySize = label.Font.SizeInPoints;

        panel.FollowDpi(2f);
        panel.ShowState(new PanelState());      // nothing heard: a message, in the subtitle's size
        float messageSize = label.Font.SizeInPoints;
        panel.ShowState(Playing("A minor"));

        Assert.Equal(keySize * 2, label.Font.SizeInPoints, 2);
        Assert.Equal(Typeface.Subtitle * 2, messageSize, 2);
    }

    [Fact]
    public void ThePanelsOwnPadding_IsMadeAgainAtTheDpiItIsAt()
    {
        using InfoPanel panel = OffScreen.Panel();
        panel.Padding = new Padding(1);      // what a window that WinForms did not scale would still hold from the DPI it came from

        panel.FollowDpi(1f);

        Assert.Equal(new Padding(panel.LogicalToDeviceUnits(16)), panel.Padding);
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(0.5f)]
    public void ThePanel_CanBeDrawnAfterItsFontsWereReplaced_AndAfterTheyWereReplacedAgain(float factor)
    {
        using InfoPanel panel = OffScreen.Panel();
        panel.ShowState(Playing("A minor"));

        panel.FollowDpi(factor);
        panel.FollowDpi(1 / factor);

        // A font that was disposed while something still held it throws when it is drawn with.
        using var picture = new Bitmap(panel.Width, panel.Height);
        panel.DrawToBitmap(picture, new Rectangle(Point.Empty, panel.Size));
    }
}
