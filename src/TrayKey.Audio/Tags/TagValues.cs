// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Audio.Tags;

/// <summary>A file's key and BPM tags, as text. <c>null</c> is no tag: a blank one, or a BPM of zero (which some programs write for "not
/// known"), reads as none.</summary>
public sealed record TagValues(string? Key, string? Bpm)
{
    public static TagValues None { get; } = new(null, null);

    /// <summary>Both values trimmed, with what says nothing made <c>null</c>.</summary>
    public static TagValues Of(string? key, string? bpm)
    {
        string? trimmedKey = string.IsNullOrWhiteSpace(key) ? null : key.Trim();
        string? trimmedBpm = string.IsNullOrWhiteSpace(bpm) ? null : bpm.Trim();
        if (trimmedBpm is not null && double.TryParse(trimmedBpm, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && number == 0)
        {
            trimmedBpm = null;
        }

        return new TagValues(trimmedKey, trimmedBpm);
    }
}
