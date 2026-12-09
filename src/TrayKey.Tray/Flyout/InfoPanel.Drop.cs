// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Flyout;

/// <summary>The panel as a drop target for a song.</summary>
internal sealed partial class InfoPanel
{
    /// <summary>A song was dropped on the panel: its path. An unpinned panel hides when Explorer takes the focus to start the drag, so this
    /// happens on a pinned panel or one opened by its shortcut during the drag.</summary>
    public event EventHandler<string>? SongDropped;

    /// <summary>False when this copy has no song analyser: the pointer says no and no cue shows.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool AcceptsSongs { get; set; } = true;

    /// <summary>Hands a dropped song on; anything that is not one song the app decodes is let go of.</summary>
    internal void DropFiles(System.Windows.Forms.IDataObject? data)
    {
        if (AcceptsSongs && Analysis.SongDrop.OneSong(data) is { } path)
        {
            SongDropped?.Invoke(this, path);
        }
    }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        drgevent.Effect = AcceptsSongs ? Analysis.SongDrop.EffectFor(drgevent.Data) : DragDropEffects.None;
        ShowDropCue(drgevent.Effect != DragDropEffects.None);
    }

    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        ShowDropCue(false);
    }

    /// <summary>Shows or hides the cue that says a song dragged over the panel would be analysed; it lays nothing out.</summary>
    internal void ShowDropCue(bool on) => DropCue.Cue(on, on && content.AnimationOn);

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        drgevent.Effect = AcceptsSongs ? Analysis.SongDrop.EffectFor(drgevent.Data) : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        ShowDropCue(false);
        DropFiles(drgevent.Data);
    }
}
