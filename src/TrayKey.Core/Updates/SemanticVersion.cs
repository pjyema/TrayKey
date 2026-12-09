// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Text.RegularExpressions;

namespace TrayKey.Core.Updates;

/// <summary>A version as semver.org 2.0 writes it, compared by its precedence rules: this project ships versions such as <c>1.0.0-beta.12</c>,
/// which come before <c>1.0.0</c> and after <c>1.0.0-beta.9</c> (a string or <see cref="Version"/> comparison gets both wrong). Build metadata
/// (<c>+abc123</c>) is read and ignored, as the standard says.</summary>
public sealed partial class SemanticVersion : IEquatable<SemanticVersion>
{
    private const int LongestAccepted = 64;

    private readonly long major;
    private readonly long minor;
    private readonly long patch;
    private readonly string[] prerelease;

    private SemanticVersion(long major, long minor, long patch, string[] prerelease)
    {
        this.major = major;
        this.minor = minor;
        this.patch = patch;
        this.prerelease = prerelease;
    }

    /// <summary>Whether this is a prerelease such as 1.0.0-beta.1.</summary>
    public bool IsPrerelease => prerelease.Length > 0;

    /// <summary>Reads <paramref name="text"/> as a version: exactly <c>major.minor.patch</c>, then perhaps <c>-prerelease</c> and <c>+build</c>.
    /// Anything else (a leading "v", a missing part, a number with a leading zero, text that is too long to be one) is not a version.</summary>
    public static bool TryParse(string? text, out SemanticVersion version)
    {
        version = null!;
        if (text is null || text.Length is 0 or > LongestAccepted)
        {
            return false;
        }

        Match match = Pattern().Match(text);
        if (!match.Success
            || !long.TryParse(match.Groups["major"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long major)
            || !long.TryParse(match.Groups["minor"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long minor)
            || !long.TryParse(match.Groups["patch"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long patch))
        {
            return false;
        }

        string[] parts = match.Groups["pre"].Success ? match.Groups["pre"].Value.Split('.') : [];
        version = new SemanticVersion(major, minor, patch, parts);
        return true;
    }

    /// <summary>Negative when <paramref name="left"/> is the older version, 0 when neither precedes the other, positive when it is newer.</summary>
    public static int Compare(SemanticVersion left, SemanticVersion right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        int core = left.major.CompareTo(right.major);
        if (core == 0)
        {
            core = left.minor.CompareTo(right.minor);
        }

        if (core == 0)
        {
            core = left.patch.CompareTo(right.patch);
        }

        if (core != 0)
        {
            return core;
        }

        // A version with no prerelease part is later than the same numbers with one.
        if (left.prerelease.Length == 0 || right.prerelease.Length == 0)
        {
            return right.prerelease.Length.CompareTo(left.prerelease.Length);
        }

        for (int i = 0; i < Math.Min(left.prerelease.Length, right.prerelease.Length); i++)
        {
            int order = CompareIdentifiers(left.prerelease[i], right.prerelease[i]);
            if (order != 0)
            {
                return order;
            }
        }

        return left.prerelease.Length.CompareTo(right.prerelease.Length);
    }

    /// <summary>Whether this version is later than <paramref name="other"/>.</summary>
    public bool IsNewerThan(SemanticVersion other) => Compare(this, other) > 0;

    /// <summary>The version without build metadata: <c>1.0.0-beta.12</c>.</summary>
    public override string ToString()
    {
        string core = string.Create(CultureInfo.InvariantCulture, $"{major}.{minor}.{patch}");
        return prerelease.Length == 0 ? core : core + "-" + string.Join('.', prerelease);
    }

    public bool Equals(SemanticVersion? other) => other is not null && Compare(this, other) == 0;

    public override bool Equals(object? obj) => Equals(obj as SemanticVersion);

    public override int GetHashCode() => HashCode.Combine(major, minor, patch, string.Join('.', prerelease));

    /// <summary>Numbers by value and before words; words by their characters.</summary>
    private static int CompareIdentifiers(string left, string right)
    {
        bool leftNumeric = IsNumeric(left);
        bool rightNumeric = IsNumeric(right);
        if (leftNumeric && rightNumeric)
        {
            // No leading zeros, so a longer number is a greater one (and nothing here can overflow).
            return left.Length != right.Length ? left.Length.CompareTo(right.Length) : string.CompareOrdinal(left, right);
        }

        if (leftNumeric != rightNumeric)
        {
            return leftNumeric ? -1 : 1;
        }

        return string.CompareOrdinal(left, right);
    }

    private static bool IsNumeric(string identifier) => identifier.All(char.IsAsciiDigit);

    // An identifier is 0, a number without a leading zero, or something with a letter or a hyphen in it.
    [GeneratedRegex(
        @"^(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)" +
        @"(?:-(?<pre>(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*))?" +
        @"(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$",
        RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
