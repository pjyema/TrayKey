// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Widgets;

/// <summary>The microphone in the panel's footer: on, the app listens to the room instead of this PC's sound. At rest it is the glyph alone, like the
/// gear; when on, the glyph in the accent's text colour on a rounded fill of the accent, which is what makes "on" readable at a glance next to
/// the gear (in high contrast the system's highlight and its text).</summary>
internal sealed class MicrophoneButton : ToggleIconButton
{
    // U+E720, the same microphone in Segoe Fluent Icons and Segoe MDL2 Assets.
    private const string Microphone = "\uE720";

    public MicrophoneButton() => ApplyText();

    public override void ApplyText()
    {
        AccessibleName = Strings.Panel_Microphone;
        AccessibleDescription = Strings.Panel_MicrophoneDescription;
    }

    /// <summary>What to draw for a state. Off, the glyph in the text colour (the hover text under the pointer, on the pointer's own fill). On, the
    /// accent's text on a fill of the accent; under the pointer the fill moves a little away from the glyph's colour, so the glyph never reads
    /// worse than it does at rest. High contrast has no in-between: the highlight and its text.</summary>
    internal static ToggleLook Look(bool on, bool hovered, bool pressed, ThemePalette palette)
    {
        bool lit = hovered || pressed;
        if (!on)
        {
            return new ToggleLook([new IconLayer(Microphone, lit ? palette.HoverText : palette.Text)]);
        }

        Color away = ColourMath.ReadableOn(palette.AccentText);
        Color fill = lit && !palette.HighContrast ? ColourMath.Mix(palette.Accent, away, pressed ? 0.25 : 0.12) : palette.Accent;
        return new ToggleLook([new IconLayer(Microphone, palette.AccentText)], fill);
    }

    protected override ToggleLook LookFor(bool on, bool hovered, bool pressed, ThemePalette palette) => Look(on, hovered, pressed, palette);
}
