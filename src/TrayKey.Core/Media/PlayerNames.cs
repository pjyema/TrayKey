// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Media;

/// <summary>Turns the app id a media session reports (<see cref="NowPlaying.SourceApp"/>) into a player's name a person knows. Windows reports an
/// app user model id: an exe name for desktop apps ("Spotify.exe"), a package id for Store apps, a short name the browser chose
/// ("MSEdge"), or a hash (Firefox's). The common players are named from a table, anything else by its readable part or not at all, and the
/// caller says "the player".</summary>
public static class PlayerNames
{
    private static readonly (string Fragment, string Name)[] Known =
    [
        ("spotify", "Spotify"),
        ("msedge", "Edge"),
        ("chromium", "Chromium"),
        ("chrome", "Chrome"),
        ("308046b0af4a39cb", "Firefox"),
        ("firefox", "Firefox"),
        ("brave", "Brave"),
        ("opera", "Opera"),
        ("vivaldi", "Vivaldi"),
        ("zunemusic", "Media Player"),
        ("applemusic", "Apple Music"),
        ("itunes", "iTunes"),
        ("tidal", "TIDAL"),
        ("deezer", "Deezer"),
        ("amazonmusic", "Amazon Music"),
        ("amazon music", "Amazon Music"),
        ("vlc", "VLC"),
        ("foobar2000", "foobar2000"),
        ("musicbee", "MusicBee"),
        ("aimp", "AIMP"),
    ];

    /// <summary>The player's name, or <c>null</c> when the id has nothing readable in it.</summary>
    public static string? Of(string sourceApp)
    {
        ArgumentNullException.ThrowIfNull(sourceApp);
        string id = sourceApp.Trim();
        foreach ((string fragment, string name) in Known)
        {
            if (StartsAToken(id, fragment))
            {
                return name;
            }
        }

        // A Store app's id is "Publisher.Name_hash!App": the app's own part, else the package's last name.
        string part = id;
        int bang = part.IndexOf('!', StringComparison.Ordinal);
        int underscore = part.IndexOf('_', StringComparison.Ordinal);
        if (underscore > 0)
        {
            part = part[..underscore];
            part = part[(part.LastIndexOf('.') + 1)..];
        }
        else if (bang >= 0)
        {
            part = part[(bang + 1)..];
        }

        if (part.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            part = part[..^4];
        }

        // A name has letters and nothing stranger than spaces, dots and dashes; a hash or a path is not one.
        bool readable = part.Length is > 0 and <= 32
            && part.Any(char.IsLetter)
            && part.All(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-')
            && !(part.Length >= 8 && part.All(char.IsAsciiHexDigit));
        return readable ? part : null;
    }

    /// <summary>Whether <paramref name="fragment"/> begins the id or one of its dotted, banged or spaced parts, so "Opera" names
    /// "Opera.exe" and "Opera.GX" but not "SoundOperator.exe".</summary>
    private static bool StartsAToken(string id, string fragment)
    {
        for (int at = id.IndexOf(fragment, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = id.IndexOf(fragment, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (at == 0 || id[at - 1] is '.' or '!' or '_' or ' ' or '\\')
            {
                return true;
            }
        }

        return false;
    }
}
