// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.Win32;

namespace TrayKey.Tray.Styling;

/// <summary>What Windows says about light and dark, kept current. The palettes follow the surfaces of Windows 11's own flyouts (the volume and
/// battery panels) rather than inventing a look: a near-black or near-white surface, a border a shade off it, text at the system's two
/// emphasis levels, controls a few levels off the surface, and the person's own accent, bent only as far as it must be to be seen.</summary>
internal static class WindowsTheme
{
    private static readonly Color DefaultAccent = Color.FromArgb(0, 120, 212);

    /// <summary>The red of an error line before it is bent to be readable on a theme's backgrounds.</summary>
    private static readonly Color ProblemRed = Color.FromArgb(200, 30, 30);

    /// <summary>A graphical object a person has to make out (WCAG 1.4.11).</summary>
    private const double GraphicContrast = 3.0;

    /// <summary>Text (WCAG 1.4.3).</summary>
    private const double TextContrast = 4.5;

    // Problem and Link depend on the accent and the backgrounds, so Of works them out; they are not the baselines' to give.
    private static readonly ThemePalette DarkBase = new(
        Surface: Color.FromArgb(44, 44, 44),
        Base: Color.FromArgb(32, 32, 32),
        Card: Color.FromArgb(43, 43, 43),
        CardStroke: Color.FromArgb(29, 29, 29),
        Border: Color.FromArgb(70, 70, 70),
        Text: Color.FromArgb(255, 255, 255),
        MutedText: Color.FromArgb(200, 200, 200),
        Fill: Color.FromArgb(57, 57, 57),
        FillHover: Color.FromArgb(64, 64, 64),
        FillPressed: Color.FromArgb(51, 51, 51),
        HoverText: Color.FromArgb(255, 255, 255),
        Accent: DefaultAccent,
        AccentText: Color.White,
        ScrollThumb: Color.FromArgb(154, 154, 154),
        ScrollThumbHover: Color.FromArgb(200, 200, 200),
        Problem: ProblemRed,
        Link: DefaultAccent);

    private static readonly ThemePalette LightBase = new(
        Surface: Color.FromArgb(243, 243, 243),
        Base: Color.FromArgb(243, 243, 243),
        Card: Color.FromArgb(251, 251, 251),
        CardStroke: Color.FromArgb(229, 229, 229),
        Border: Color.FromArgb(214, 214, 214),
        Text: Color.FromArgb(26, 26, 26),
        MutedText: Color.FromArgb(96, 96, 96),
        Fill: Color.FromArgb(252, 252, 252),
        FillHover: Color.FromArgb(246, 246, 246),
        FillPressed: Color.FromArgb(238, 238, 238),
        HoverText: Color.FromArgb(26, 26, 26),
        Accent: DefaultAccent,
        AccentText: Color.White,
        ScrollThumb: Color.FromArgb(133, 133, 133),
        ScrollThumbHover: Color.FromArgb(95, 95, 95),
        Problem: ProblemRed,
        Link: DefaultAccent);

    /// <summary>Forces a theme, for the snapshot tool. <c>null</c> follows Windows.</summary>
    public static bool? ForcedDark { get; set; }

    /// <summary>Forces high contrast on (with its black theme's colours) for the snapshot tool, which cannot change Windows' own setting.</summary>
    public static bool ForcedHighContrast { get; set; }

    public static bool IsDark => ForcedDark ?? !AppsUseLightTheme();

    /// <summary>What to paint with now: high contrast's own colours if that is on, otherwise light or dark with the accent.</summary>
    public static ThemePalette Palette =>
        ForcedHighContrast ? HighContrastBlack
        : ForcedDark is null && SystemInformation.HighContrast ? FromSystemColours()
        : Of(IsDark);

    public static ThemePalette Of(bool dark) => Of(dark, SystemAccent());

    public static ThemePalette Of(bool dark, Color accent)
    {
        ThemePalette baseline = dark ? DarkBase : LightBase;
        Color visible = ColourMath.EnsureContrast(accent, baseline.Surface, GraphicContrast);
        Color[] grounds = [baseline.Surface, baseline.Base, baseline.Card];
        return baseline with
        {
            Accent = visible,
            AccentText = ColourMath.ReadableOn(visible),
            Problem = ColourMath.EnsureContrast(ProblemRed, TextContrast, grounds),
            Link = ColourMath.EnsureContrast(visible, TextContrast, grounds),
        };
    }

    /// <summary>What Windows' "High contrast #1" (black) theme sets: black, white, yellow-green, cyan. The snapshot tool
    /// shows this palette to review the panel's high-contrast look, since a session must not turn a person's high
    /// contrast on to look at it.</summary>
    public static ThemePalette HighContrastBlack { get; } = new(
        Surface: Color.Black,
        Base: Color.Black,
        Card: Color.Black,
        CardStroke: Color.White,
        Border: Color.White,
        Text: Color.White,
        MutedText: Color.White,
        Fill: Color.Black,
        FillHover: Color.FromArgb(26, 235, 255),
        FillPressed: Color.FromArgb(26, 235, 255),
        HoverText: Color.Black,
        Accent: Color.FromArgb(26, 235, 255),
        AccentText: Color.Black,
        ScrollThumb: Color.White,
        ScrollThumbHover: Color.FromArgb(26, 235, 255),
        Problem: Color.White,
        Link: Color.Yellow,
        HighContrast: true);

    /// <summary>Raised when the person changes light or dark, the accent, or high contrast while the app runs.</summary>
    public static event EventHandler? Changed
    {
        add
        {
            if (changed is null)
            {
                SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            }

            changed += value;
        }

        remove
        {
            changed -= value;
            if (changed is null)
            {
                SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            }
        }
    }

    private static EventHandler? changed;

    /// <summary>Runs <paramref name="apply"/> on <paramref name="window"/>'s own thread whenever the theme changes, until the returned handle is
    /// disposed: Windows raises the change on a thread of its own, and a control must not be touched from there. A window with no handle
    /// yet takes the palette as it is when it is next drawn.</summary>
    public static IDisposable Follow(Control window, Action apply)
    {
        void OnChanged(object? sender, EventArgs e)
        {
            if (!window.IsHandleCreated || window.IsDisposed)
            {
                return;
            }

            try
            {
                window.BeginInvoke(apply);
            }
            catch (InvalidOperationException)
            {
                // The window is being torn down as the theme changes; there is nothing left to recolour.
            }
        }

        Changed += OnChanged;
        return new Subscription(() => Changed -= OnChanged);
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        public void Dispose() => unsubscribe();
    }

    private static ThemePalette FromSystemColours() => new(
        Surface: SystemColors.Window,
        Base: SystemColors.Window,
        Card: SystemColors.Window,
        CardStroke: SystemColors.WindowText,
        Border: SystemColors.WindowFrame,
        Text: SystemColors.WindowText,
        MutedText: SystemColors.WindowText,      // grey text is what high contrast exists to take away
        Fill: SystemColors.Control,
        FillHover: SystemColors.Highlight,
        FillPressed: SystemColors.Highlight,
        HoverText: SystemColors.HighlightText,
        Accent: SystemColors.Highlight,
        AccentText: SystemColors.HighlightText,
        ScrollThumb: SystemColors.WindowText,
        ScrollThumbHover: SystemColors.Highlight,
        Problem: SystemColors.WindowText,
        Link: SystemColors.HotTrack,
        HighContrast: true);

    private static bool AppsUseLightTheme() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;

    /// <summary>The accent colour from Personalization: a DWORD in 0xAABBGGRR order.</summary>
    private static Color SystemAccent() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int abgr
            ? Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF)
            : DefaultAccent;

    private static void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle
            or UserPreferenceCategory.Accessibility)
        {
            NotifyChanged();
        }
    }

    /// <summary>Tells everything following the theme that it changed: what Windows' own notification does, which the tests do by hand.</summary>
    internal static void NotifyChanged() => changed?.Invoke(null, EventArgs.Empty);
}
