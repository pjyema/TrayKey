// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Evaluation;

namespace TrayKey.Cli;

/// <summary><c>--gaps 3:6</c>: after every <see cref="SoundSeconds"/> of a track, <see cref="SilenceSeconds"/> of silence
/// (<see cref="AudioSplice.InsertSilences"/>).</summary>
internal readonly record struct GapPattern(double SoundSeconds, double SilenceSeconds)
{
    /// <summary>Reads <c>sound:silence</c>, two positive numbers of seconds.</summary>
    public static bool TryParse(string? text, out GapPattern pattern)
    {
        pattern = default;
        string[] parts = text?.Split(':') ?? [];
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double sound)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double silence)
            || sound <= 0 || silence <= 0)
        {
            return false;
        }

        pattern = new GapPattern(sound, silence);
        return true;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{SoundSeconds:0.##}:{SilenceSeconds:0.##}");
}
