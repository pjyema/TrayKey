// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;

namespace TrayKey.Tray.App;

/// <summary>The app's version, set once in <c>Directory.Build.props</c> and checked against the release tag by CI.</summary>
internal static class AppVersion
{
    /// <summary>What the build says it is, with the commit it was built from when the build knew it: "1.0.0+4e79bd8a1c2f".</summary>
    public static string Full { get; } = Shorten(
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown");

    public static string Display => Full.Split('+')[0];

    /// <summary>Whether this is a beta build ("1.0.0-beta.18": a version with a pre-release part), which keeps a more detailed log. A release
    /// is "1.0.0", so its log stays as small as it was.</summary>
    public static bool IsBeta => IsBetaVersion(Display);

    internal static bool IsBetaVersion(string version) => version.Contains('-', StringComparison.Ordinal);

    /// <summary>The SDK appends the whole 40-character commit id; twelve are enough to find it.</summary>
    private static string Shorten(string version)
    {
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 && version.Length > plus + 13 ? version[..(plus + 13)] : version;
    }
}
