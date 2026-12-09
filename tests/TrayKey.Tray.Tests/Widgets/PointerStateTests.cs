// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The pointer state the panel's own-drawn buttons share: over, pressed, let go, gone; and a repaint on each.</summary>
[Collection(WindowsCollection.Name)]
public class PointerStateTests
{
    private sealed class Probe : Button
    {
        public int Repaints { get; private set; }

        public void PointerEnters() => OnMouseEnter(EventArgs.Empty);

        public void PointerLeaves() => OnMouseLeave(EventArgs.Empty);

        public void Down(MouseButtons button) => OnMouseDown(new MouseEventArgs(button, 1, 1, 1, 0));

        public void Up(MouseButtons button) => OnMouseUp(new MouseEventArgs(button, 1, 1, 1, 0));

        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            Repaints++;
            base.OnInvalidated(e);
        }
    }

    /// <summary>A control with a window handle, so that invalidating it is a repaint asked for and can be counted.</summary>
    private static Probe Handled()
    {
        var probe = new Probe();
        _ = probe.Handle;
        return probe;
    }

    [Fact]
    public void ItFollowsThePointer_OverPressedReleasedAndGone()
    {
        using Probe probe = Handled();
        var pointer = new PointerState(probe);
        Assert.False(pointer.Lit);

        probe.PointerEnters();
        Assert.True(pointer.Hovered);
        Assert.False(pointer.Pressed);
        Assert.True(pointer.Lit);

        probe.Down(MouseButtons.Left);
        Assert.True(pointer.Hovered);
        Assert.True(pointer.Pressed);

        probe.Up(MouseButtons.Left);
        Assert.True(pointer.Hovered);
        Assert.False(pointer.Pressed);

        probe.PointerLeaves();
        Assert.False(pointer.Hovered);
        Assert.False(pointer.Lit);
    }

    [Fact]
    public void OnlyTheLeftButtonPresses()
    {
        using Probe probe = Handled();
        var pointer = new PointerState(probe);
        probe.PointerEnters();

        probe.Down(MouseButtons.Right);

        Assert.False(pointer.Pressed);
    }

    [Fact]
    public void LeavingLetsGoOfAPress()
    {
        using Probe probe = Handled();
        var pointer = new PointerState(probe);
        probe.PointerEnters();
        probe.Down(MouseButtons.Left);

        probe.PointerLeaves();

        Assert.False(pointer.Pressed);
        Assert.False(pointer.Hovered);
    }

    [Fact]
    public void EveryChange_AsksTheControlToRepaint()
    {
        using Probe probe = Handled();
        _ = new PointerState(probe);
        int before = probe.Repaints;

        probe.PointerEnters();
        probe.Down(MouseButtons.Left);
        probe.Up(MouseButtons.Left);
        probe.PointerLeaves();

        Assert.True(probe.Repaints - before >= 4, $"{probe.Repaints - before} repaints for four changes");
    }

    [Fact]
    public void ShowingItAsPointedAt_AndResetting_WorkWithoutAPointer()
    {
        using Probe probe = Handled();
        var pointer = new PointerState(probe);

        pointer.ShowAsPointedAt(hovered: true, pressed: true);
        Assert.True(pointer.Hovered);
        Assert.True(pointer.Pressed);

        pointer.Reset();
        Assert.False(pointer.Hovered);
        Assert.False(pointer.Pressed);
    }
}
