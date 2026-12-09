// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Flyout;

/// <summary>
/// The panel's title: a key's name ("D♭ major", "Si♭ menor") drawn with <see cref="KeyGlyphs"/>, so its flat or sharp has the letter's
/// weight instead of coming from a fallback font, thin and after a gap. For anything else ("Listening…", "Nothing playing") it is an
/// ordinary label. Its <see cref="Control.Text"/> stays the plain words, which sets its preferred size in a layout, and its accessible
/// name is the name with the accidental in words ("D flat major", "Si bemol menor"), so a screen reader never has to decide what to make of ♭.
/// </summary>
internal sealed class KeyNameLabel : Label
{
    private KeyName? key;

    public void ShowKey(KeyName value)
    {
        key = value;
        Text = value.Display;
        AccessibleName = value.Spoken;
        Invalidate();
    }

    public void ShowMessage(string message)
    {
        key = null;
        Text = message;
        AccessibleName = null;
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (key is not { } shown)
        {
            return base.GetPreferredSize(proposedSize);
        }

        // A key is drawn on one line whatever room it is offered, so its height is one line's: a layout that offers the width of its own widest
        // line (the key's name measured as the glyphs draw it) would otherwise have the plain text, a little wider, wrapped.
        Size plain = base.GetPreferredSize(Size.Empty);

        using KeyGlyphRun name = KeyGlyphs.ComposeName(shown, DpiFonts.EmPixels(Font));
        return new Size((int)Math.Ceiling(name.Ink.Right) + 1, plain.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (key is not { } shown)
        {
            base.OnPaint(e);
            return;
        }

        float em = DpiFonts.EmPixels(Font);      // the same size the layout was given, whatever Graphics it is painted into
        using KeyGlyphRun name = KeyGlyphs.ComposeName(shown, em);
        name.Offset(0, KeyGlyphs.Ascent(Font.FontFamily, Font.Style, em));
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        name.Draw(e.Graphics, ForeColor);
    }
}
