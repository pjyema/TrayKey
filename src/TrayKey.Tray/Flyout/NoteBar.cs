// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Flyout;

/// <summary>
/// One of the twelve bars of the notes view: the note as the key would spell it ("B♭" in A♭ major, "A♯" in B major), how much of it was
/// heard (0-1, the strongest note being 1), whether it is in the detected key's scale (everything is, with no key) and whether it is the tonic.
/// </summary>
internal readonly record struct NoteBar(string Label, float Strength, bool InScale, bool IsTonic);
