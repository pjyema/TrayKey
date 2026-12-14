// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Updates;

/// <summary>Reads a release's <c>SHA256SUMS.txt</c>: one line per file, 64 lowercase hex digits, two spaces and the name, as the release script
/// writes it.</summary>
public static class ChecksumList
{
    private const int HashLength = 64;

    private const int Separator = 2;

    /// <summary>The hash of <paramref name="name"/> in <paramref name="text"/>, or <c>false</c> unless exactly one line is for that whole name. Lines
    /// end in LF or CRLF; an uppercase hash, a single space, or a name that only begins the same does not count, and a file listed twice is
    /// refused, since two answers means one of them is not the release's.</summary>
    public static bool TryFind(string? text, string? name, out string hash)
    {
        hash = string.Empty;
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(name))
        {
            return false;
        }

        string? found = null;
        foreach (string raw in text.Split('\n'))
        {
            ReadOnlySpan<char> line = raw.AsSpan().TrimEnd('\r');
            if (line.Length != HashLength + Separator + name.Length
                || line[HashLength] != ' '
                || line[HashLength + 1] != ' '
                || !line[(HashLength + Separator)..].SequenceEqual(name)
                || !IsLowercaseHex(line[..HashLength]))
            {
                continue;
            }

            if (found is not null)
            {
                return false;
            }

            found = line[..HashLength].ToString();
        }

        if (found is null)
        {
            return false;
        }

        hash = found;
        return true;
    }

    private static bool IsLowercaseHex(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }
}
