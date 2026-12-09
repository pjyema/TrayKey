// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Styling;

/// <summary>
/// The colours of one theme. The panel, the toast and the menu sit on <see cref="Surface"/>; Settings and the welcome sit on
/// <see cref="Base"/>, with <see cref="Card"/>s (outlined by <see cref="CardStroke"/>) on it. Text is <see cref="Text"/> and the dimmer
/// <see cref="MutedText"/>; <see cref="Problem"/> and <see cref="Link"/> are the colours of an error line and a link, each readable on all
/// three backgrounds. A control has a <see cref="Fill"/> at rest, under the pointer and pressed (with <see cref="HoverText"/> on those) and a
/// <see cref="Border"/>. The thin scrollbar's thumb is <see cref="ScrollThumb"/>, and <see cref="ScrollThumbHover"/> under the pointer. The
/// <see cref="Accent"/> is the person's, bent only as far as it must be to be seen, and <see cref="AccentText"/> is the text on it. In high
/// contrast the colours are the system's own, the wheel's colours are not used, and <see cref="HighContrast"/> says so.
/// </summary>
internal sealed record ThemePalette(
    Color Surface,
    Color Base,
    Color Card,
    Color CardStroke,
    Color Border,
    Color Text,
    Color MutedText,
    Color Fill,
    Color FillHover,
    Color FillPressed,
    Color HoverText,
    Color Accent,
    Color AccentText,
    Color ScrollThumb,
    Color ScrollThumbHover,
    Color Problem,
    Color Link,
    bool HighContrast = false);
