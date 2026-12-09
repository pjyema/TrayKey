// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// A hidden panel lays nothing out: a reading every few seconds must cost it nothing (M6), and what it was last handed is
/// laid out as it opens. Built, not shown, like the accessibility tests: no window is created.
/// </summary>
[Collection(WindowsCollection.Name)]
public class HiddenPanelTests
{
    private static PanelState Playing(string key, ListeningState state = ListeningState.Listening) => new()
    {
        Reading = new ListeningReading(
            state,
            new KeyEstimate(KeyNotation.Parse(key), 0.9, 0.95, true, 15),
            null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero),
    };

    private static string[] Names(Control root)
    {
        static IEnumerable<Control> Descendants(Control parent) =>
            parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

        return [.. Descendants(root).Select(control => control.AccessibleName).OfType<string>()];
    }

    [Fact]
    public void AStateHandedToAHiddenPanel_IsNotLaidOut_UntilItIsAskedFor()
    {
        using var panel = new InfoPanel();

        panel.ShowState(Playing("A minor"));

        Assert.DoesNotContain("Key code Am", Names(panel));

        panel.LayOutPending();

        Assert.Contains("Key code Am", Names(panel));
    }

    [Fact]
    public void OnlyTheLatestStateHandedToAHiddenPanel_Matters()
    {
        using var panel = new InfoPanel();

        panel.ShowState(Playing("A minor"));
        panel.ShowState(Playing("C major"));
        panel.LayOutPending();

        string[] names = Names(panel);
        Assert.Contains("Key code C", names);
        Assert.DoesNotContain("Key code Am", names);
    }

    [Fact]
    public void ARestInATrackThatIsPlaying_KeepsTheKeyOnShow_ButNothingPlayingDimsIt()
    {
        static string[] Texts(Control root)
        {
            static IEnumerable<Control> Descendants(Control parent) =>
                parent.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

            return [.. Descendants(root).Select(control => control.Text)];
        }

        using var resting = new InfoPanel();
        resting.ShowState(Playing("A minor", ListeningState.Quiet));
        resting.LayOutPending();

        using var idle = new InfoPanel();
        idle.ShowState(Playing("A minor", ListeningState.Idle));
        idle.LayOutPending();

        Assert.DoesNotContain("Last heard", Texts(resting));   // the song is still playing: no "Last heard"
        Assert.Contains("Last heard", Texts(idle));
        Assert.Contains("Key code Am", Names(resting));
    }

    [Fact]
    public void AHiddenPanelHandedStatesForAMinute_StartsNoClock_AndDrawsNoFrame()
    {
        // Nothing the panel adds runs while it is hidden (M6): a reading every 2.5 s for a minute, each asking for motion, costs no timer.
        using var panel = new InfoPanel();

        for (int reading = 0; reading < 24; reading++)
        {
            panel.ShowState(Playing(reading % 2 == 0 ? "A minor" : "C major") with { Animate = true });
        }

        Assert.False(panel.Clock.IsRunning);
        Assert.False(panel.Clock.HasThreadForTest);
        Assert.Equal(0, panel.Clock.Frames);
    }

    [Fact]
    public void LayingOutTwice_ChangesNothingTheSecondTime()
    {
        using var panel = new InfoPanel();
        panel.ShowState(Playing("A minor"));
        panel.LayOutPending();
        Size size = panel.ClientSize;

        panel.LayOutPending();

        Assert.Equal(size, panel.ClientSize);
        Assert.Contains("Key code Am", Names(panel));
    }
}
