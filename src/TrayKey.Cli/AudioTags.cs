// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using Windows.Storage;

namespace TrayKey.Cli;

/// <summary><c>--labels tags</c>: a file's key as its tags say, the tag Mixed In Key writes. MP3's <c>TKEY</c> is read through the Windows
/// property system (<c>System.Music.InitialKey</c>), so no tag library is needed; Windows does not expose FLAC's Vorbis comments, so
/// <see cref="FlacTags"/> reads its <c>INITIALKEY</c>.</summary>
[SupportedOSPlatform("windows10.0.10240.0")]
internal static class AudioTags
{
    private const string InitialKeyProperty = "System.Music.InitialKey";

    /// <summary>The file's initial-key tag, trimmed, or null when it has none or its tags cannot be read.</summary>
    public static string? InitialKey(string path)
    {
        if (string.Equals(Path.GetExtension(path), ".flac", StringComparison.OrdinalIgnoreCase))
        {
            return FlacTags.InitialKey(path);
        }

        try
        {
            StorageFile file = StorageFile.GetFileFromPathAsync(Path.GetFullPath(path)).AsTask().GetAwaiter().GetResult();
            IDictionary<string, object> properties = file.Properties
                .RetrievePropertiesAsync([InitialKeyProperty]).AsTask().GetAwaiter().GetResult();
            return properties.TryGetValue(InitialKeyProperty, out object? value) && value is string text && text.Trim().Length > 0
                ? text.Trim()
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                                              or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
