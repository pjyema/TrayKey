// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>
/// A pinned panel can be dragged anywhere and stays there until it is unpinned; an unpinned one is a flyout and does not move. The drag itself is
/// Windows' own move loop, so these tests send the two messages that bracket it, as Windows does, and check what the panel makes of them.
/// </summary>
[Collection(WindowsCollection.Name)]
public partial class PanelMoveTests
{
    private const int EnterSizeMove = 0x0231;
    private const int ExitSizeMove = 0x0232;

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private static PanelState Playing() => new()
    {
        Capture = new CaptureStatus(true, "Speakers", CaptureProblem.None),
        Reading = new ListeningReading(
            ListeningState.Listening,
            new KeyEstimate(KeyNotation.Parse("A minor"), 0.9, 0.95, true, 15),
            null, null, null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero, false, TimeSpan.Zero),
    };

    /// <summary>The tallest state the panel gets: the missing-model notice over the key, the notes and a list of recent tracks.</summary>
    private static PanelState TallPlaying()
    {
        var estimate = new KeyEstimate(KeyNotation.Parse("F# minor"), 0.8, 0.9, true, 15);
        TrackEntry[] recent = [.. Enumerable.Range(0, 6).Select(index => new TrackEntry(new NowPlaying($"Track {index}", "Artist", "Spotify"),
            estimate, new TempoEstimate(120 + index, 0.9, true, 15)))];
        Assert.True(PitchProfile.TryCreate([0.5, 0, 0.5, 0, 0.9, 0.4, 0, 0.5, 0.2, 1, 0, 0.4], out PitchProfile? pitch));
        return Playing() with { Notice = PanelNotices.ModelMissing, KeyMode = KeyDetectionMode.Basic, Pitch = pitch, Recent = recent };
    }

    private static InfoPanel Panel(bool pinned)
    {
        var panel = new InfoPanel
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
            Pinned = pinned,
        };
        panel.ShowState(Playing());
        panel.Show();
        return panel;
    }

    private static Rectangle Work => Screen.PrimaryScreen!.WorkingArea;

    /// <summary>Does what Windows does around a drag: the message that begins it, the panel moving, and the message that ends it.</summary>
    private static void Drag(InfoPanel panel, Point to)
    {
        _ = SendMessage(panel.Handle, EnterSizeMove, IntPtr.Zero, IntPtr.Zero);
        panel.Location = to;
        _ = SendMessage(panel.Handle, ExitSizeMove, IntPtr.Zero, IntPtr.Zero);
    }

    [Fact]
    public void APinnedPanel_LetGoSomewhereElse_SaysWhereItIsNow()
    {
        using InfoPanel panel = Panel(pinned: true);
        var told = new List<Point>();
        panel.PlaceMoved += (_, place) => told.Add(place);

        Drag(panel, new Point(Work.Left + 100, Work.Top + 80));

        Assert.Equal([new Point(Work.Left + 100, Work.Top + 80)], told);
        Assert.Equal(new Point(Work.Left + 100, Work.Top + 80), panel.PinnedPlace);
    }

    [Fact]
    public void APressThatDidNotMoveIt_IsNotAChoiceOfPlace()
    {
        using InfoPanel panel = Panel(pinned: true);
        int told = 0;
        panel.PlaceMoved += (_, _) => told++;

        Drag(panel, panel.Location);

        Assert.Equal(0, told);
        Assert.Null(panel.PinnedPlace);
    }

    [Fact]
    public void AnUnpinnedPanel_IsAFlyout_AndItsMovesAreNotRemembered()
    {
        using InfoPanel panel = Panel(pinned: false);
        int told = 0;
        panel.PlaceMoved += (_, _) => told++;

        Drag(panel, new Point(Work.Left + 100, Work.Top + 80));

        Assert.Equal(0, told);
        Assert.Null(panel.PinnedPlace);
    }

    [Fact]
    public void UnpinningThePanel_ForgetsWhereItWas()
    {
        using InfoPanel panel = Panel(pinned: true);
        Drag(panel, new Point(Work.Left + 100, Work.Top + 80));
        Assert.NotNull(panel.PinnedPlace);

        panel.Pinned = false;

        Assert.Null(panel.PinnedPlace);
    }

    [Fact]
    public void APinnedPanelOpensWhereItWasPut_IfThatStillFitsOnAScreen()
    {
        using InfoPanel panel = Panel(pinned: true);
        panel.Hide();
        var place = new Point(Work.Left + 120, Work.Top + 60);
        panel.PinnedPlace = place;

        panel.ShowNearTray(new Point(Work.Right - 5, Work.Bottom + 5));

        Assert.Equal(place, panel.Location);
    }

    [Fact]
    public void APlaceThatIsNoLongerOnAScreen_FallsBackToTheTray()
    {
        using InfoPanel panel = Panel(pinned: true);
        panel.Hide();
        panel.PinnedPlace = new Point(-32000, -32000);          // the monitor it was on is gone

        panel.ShowNearTray(new Point(Work.Right - 5, Work.Bottom + 5));

        Assert.NotEqual(new Point(-32000, -32000), panel.Location);
        Assert.True(Work.Contains(new Rectangle(panel.Location, panel.Size)), "and it is on a screen, at the tray");
    }

    [Fact]
    public void APanelPutInTheLowerHalf_GrowsUp_APanelInTheUpperHalfGrowsDown()
    {
        // The rule: a moved panel keeps its nearer screen edge as it grows, unless it has grown taller than the room, when the edge of the
        // working area holds it. A build machine's screen can be small (this state, a notice with the notes and the recent tracks under
        // it, is taller than 700 pixels at 100 %), so each half asserts the strong form when the panel fits and the clamped form when it does not.
        var taller = TallPlaying();

        using InfoPanel low = Panel(pinned: true);
        low.Hide();
        low.PinnedPlace = new Point(Work.Left + 100, Work.Bottom - low.Height - 40);
        low.ShowNearTray();
        (int bottom, int topBefore) = (low.Bottom, low.Top);

        low.ShowState(taller);

        if (bottom - low.Height >= Work.Top)
        {
            Assert.Equal(bottom, low.Bottom);                    // the bottom edge stayed where it was put
        }
        else
        {
            Assert.Equal(Work.Top, low.Top);                     // no room above: the top of the working area holds it
        }

        Assert.True(low.Top < topBefore, "and it grew upward");

        using InfoPanel high = Panel(pinned: true);
        high.Hide();
        high.PinnedPlace = new Point(Work.Left + 100, Work.Top + 40);
        high.ShowNearTray();
        (int top, int bottomBefore) = (high.Top, high.Bottom);

        high.ShowState(taller);

        if (top + high.Height <= Work.Bottom)
        {
            Assert.Equal(top, high.Top);                         // the top edge stayed
        }
        else
        {
            Assert.Equal(Math.Max(Work.Top, Work.Bottom - high.Height), high.Top);      // no room below: the bottom of the working area holds it
        }

        Assert.True(high.Bottom > bottomBefore, "and it grew downward");
    }

    [Fact]
    public void EverythingThatIsNotAControlOfItsOwn_StartsAMove_AndNothingElseDoes()
    {
        using var panel = new InfoPanel();
        Control[] all = [.. Descendants(panel)];

        Assert.All(all.OfType<Label>(), label => Assert.True(PanelMove.StartsAMove(label), $"'{label.Text}'"));
        Assert.All(all.OfType<NotesView>(), view => Assert.True(PanelMove.StartsAMove(view)));
        Assert.All(all.OfType<KeyTile>(), tile => Assert.True(PanelMove.StartsAMove(tile)));
        Assert.All(all.OfType<TableLayoutPanel>(), layout => Assert.True(PanelMove.StartsAMove(layout)));

        Assert.All(all.OfType<PinButton>(), button => Assert.False(PanelMove.StartsAMove(button)));
        Assert.All(all.OfType<IconButton>(), button => Assert.False(PanelMove.StartsAMove(button)));
        Assert.All(all.OfType<FluentButton>(), button => Assert.False(PanelMove.StartsAMove(button)));
        Assert.All(all.OfType<TrackList>(), list => Assert.False(PanelMove.StartsAMove(list)));
    }
}
