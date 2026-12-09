// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// Every piece of text a person can meet in a window, a menu or a tooltip: what is drawn, what a screen reader says, and what a drop-down
/// offers. Used to look for words that never moved to the resources (<see cref="NoPlainEnglishTests"/>).
/// </summary>
internal static class TextWalk
{
    /// <summary>The texts of <paramref name="root"/> and everything inside it, visible or not, each with where it was found.</summary>
    public static IEnumerable<(string Where, string Text)> Of(Control root, Func<Control, string>? toolTipOf = null)
    {
        foreach (Control control in Descendants(root))
        {
            string where = $"{control.GetType().Name} '{control.Name}'";
            foreach ((string kind, string? text) in new[] { ("Text", control.Text), ("AccessibleName", control.AccessibleName),
                ("AccessibleDescription", control.AccessibleDescription), ("ToolTip", toolTipOf?.Invoke(control)) })
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return ($"{where} {kind}", text);
                }
            }

            if (control is ComboBox combo)
            {
                foreach (object? item in combo.Items)
                {
                    if (item?.ToString() is { Length: > 0 } text)
                    {
                        yield return ($"{where} item", text);
                    }
                }
            }
        }
    }

    /// <summary>The texts of a menu and its submenus.</summary>
    public static IEnumerable<(string Where, string Text)> Of(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            foreach ((string kind, string? text) in new[] { ("Text", item.Text), ("ToolTipText", item.ToolTipText), ("AccessibleName",
                item.AccessibleName) })
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return ($"{item.GetType().Name} {kind}", text);
                }
            }

            if (item is ToolStripMenuItem { ShortcutKeyDisplayString.Length: > 0 } shortcut)
            {
                yield return ($"{item.GetType().Name} shortcut", shortcut.ShortcutKeyDisplayString!);
            }

            if (item is ToolStripDropDownItem { HasDropDownItems: true } parent)
            {
                foreach ((string where, string text) in Of(parent.DropDownItems))
                {
                    yield return (where, text);
                }
            }
        }
    }

    /// <summary>The control and everything inside it.</summary>
    public static IEnumerable<Control> Descendants(Control root)
    {
        yield return root;
        foreach (Control child in root.Controls)
        {
            foreach (Control inner in Descendants(child))
            {
                yield return inner;
            }
        }
    }
}
