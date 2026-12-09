// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>Windows 11's typeface: Segoe UI Variable where it is installed, Segoe UI before it. Sizes follow the Windows type ramp: caption 12 px,
/// body 14 px, subtitle 20 px, title 28 px (at 96 DPI 9, 10.5, 15 and 21 points; WinForms scales points with the monitor). The ramp's fifth
/// role, body strong, is body size in the semibold weight (<see cref="BodyStrong"/>): section headers and the name of a setting.</summary>
internal static class Typeface
{
    public const float Caption = 9f;
    public const float Body = 10.5f;
    public const float Subtitle = 15f;
    public const float Title = 21f;

    private static readonly bool HasVariable = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Text");
    private static readonly bool HasFluentIcons = FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons");
    private static readonly bool HasVariableSemibold = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Text Semibold");

    private static readonly bool HasDisplaySemibold = FontFamily.Families.Any(f => f.Name == "Segoe UI Variable Display Semibold");

    public static string Text => HasVariable ? "Segoe UI Variable Text" : "Segoe UI";

    public static string Display => HasVariable ? "Segoe UI Variable Display" : "Segoe UI";

    /// <summary>The semibold weight of <see cref="Text"/>: its own family, as GDI+ names a variable font's weights, or Segoe UI Semibold.</summary>
    public static string TextSemibold => HasVariableSemibold ? "Segoe UI Variable Text Semibold" : "Segoe UI Semibold";

    /// <summary>Windows 11's icon font, Segoe Fluent Icons, or Segoe MDL2 Assets before it: both have the glyphs the tray uses (the gear,
    /// U+E713), in the same places.</summary>
    public static string Icons => HasFluentIcons ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    public static Font Of(float points, FontStyle style = FontStyle.Regular) =>
        new(points > Body ? Display : Text, points, style, GraphicsUnit.Point);

    /// <summary>Body strong: body size, semibold.</summary>
    public static Font BodyStrong() => new(TextSemibold, Body, FontStyle.Regular, GraphicsUnit.Point);

    /// <summary>Semibold at any size: Windows' ramp sets its subtitle and title in semibold and says not to use bold. Above body size it is the
    /// display cut's semibold, where installed, else Segoe UI Semibold; at body size and below, <see cref="TextSemibold"/>. The same family as
    /// <see cref="Of"/> in another weight, never a new typeface.</summary>
    public static Font Strong(float points) =>
        new(points > Body ? (HasDisplaySemibold ? "Segoe UI Variable Display Semibold" : "Segoe UI Semibold") : TextSemibold, points,
            FontStyle.Regular, GraphicsUnit.Point);

    /// <summary>An icon-font font: 12 points is 16 px at 100 %, the size of Windows 11's own flyout glyphs.</summary>
    public static Font IconOf(float points) => new(Icons, points, FontStyle.Regular, GraphicsUnit.Point);
}
