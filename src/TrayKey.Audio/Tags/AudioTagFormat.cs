// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio.Tags;

/// <summary>The kinds of file whose key and BPM tags can be written.</summary>
public enum AudioTagFormat
{
    Mp3,
    Flac,
    OggVorbis,
    Opus,
    M4a,
}
