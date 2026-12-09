// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>The pin at the panel's top right: on, it keeps the panel over other windows until it is turned off. The same subtle icon-button look as
/// the gear; the outline pin at rest, the filled pin with its needle in the accent colour when on.</summary>
internal sealed class PinButton : ToggleIconButton
{
    // U+E840 and U+E842, not U+E718 and U+E841: Segoe Fluent Icons draws U+E718 and U+E840 as the outline pin and U+E841 and U+E842 as the
    // filled one, but Segoe MDL2 Assets (the fallback) draws U+E718 and U+E841 sideways. Only this pair is the same tilted pin in both
    // fonts. U+E842 is only the fill layer, the head with no needle: drawn under the outline, never alone.
    private const string Outline = "\uE840";
    private const string Fill = "\uE842";

    public PinButton() => ApplyText();

    public override void ApplyText()
    {
        AccessibleName = Strings.Panel_KeepOnTop;
        AccessibleDescription = Strings.Panel_KeepOnTopDescription;
    }

    /// <summary>What to draw for a state, in <see cref="Typeface.Icons"/>. Off, the outline. On, the fill and then the outline over it, in one
    /// colour: the accent at rest and, under the pointer, the accent bent to 3:1 against the pointer's fill (a dark theme's fill is nearly
    /// as light as the accent); in high contrast the pointer's fill is the accent itself, so the pin takes the hover text.</summary>
    internal static IconLayer[] LayersFor(bool on, bool hovered, bool pressed, ThemePalette palette)
    {
        bool lit = hovered || pressed;
        if (!on)
        {
            return [new IconLayer(Outline, lit ? palette.HoverText : palette.Text)];
        }

        Color colour = !lit ? palette.Accent
            : palette.HighContrast ? palette.HoverText
            : ColourMath.EnsureContrast(palette.Accent, pressed ? palette.FillPressed : palette.FillHover, 3.0);
        return [new IconLayer(Fill, colour), new IconLayer(Outline, colour)];
    }

    protected override ToggleLook LookFor(bool on, bool hovered, bool pressed, ThemePalette palette) =>
        new(LayersFor(on, hovered, pressed, palette));
}
