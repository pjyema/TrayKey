// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>
/// The grammar of every manifest the evaluation tools read, and a manifest of annotated tracks: one line each, <c>audio | reference</c>, as the
/// key manifests are <c>audio | key</c>. Fields are separated by <c>|</c>, a tab or <c>;</c>; blank lines and lines starting with <c>#</c> are
/// skipped; a relative path is taken from the manifest's own folder, so a manifest and its files can be moved together.
/// </summary>
public static class ReferenceManifest
{
    private static readonly char[] Separators = ['|', '\t', ';'];

    public static IEnumerable<ManifestLine> Lines(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        int number = 0;
        foreach (string line in lines)
        {
            number++;
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            yield return new ManifestLine(number, trimmed, trimmed.Split(Separators, StringSplitOptions.TrimEntries));
        }
    }

    /// <summary>A path from a manifest, without its quotes, made absolute from <paramref name="baseDirectory"/> (the manifest's folder).</summary>
    public static string ResolvePath(string path, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Path.GetFullPath(Path.Combine(baseDirectory, path.Trim('"')));
    }

    /// <summary>Reads the lines of a manifest of annotated tracks, relative paths taken from <paramref name="baseDirectory"/>.</summary>
    /// <exception cref="FormatException">A line is not <c>audio | reference</c>.</exception>
    public static IReadOnlyList<ReferenceEntry> Parse(IEnumerable<string> lines, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentException.ThrowIfNullOrEmpty(baseDirectory);

        var entries = new List<ReferenceEntry>();
        foreach (ManifestLine line in Lines(lines))
        {
            if (line.Fields.Count != 2 || line.Fields[0].Length == 0 || line.Fields[1].Length == 0)
            {
                throw new FormatException($"line {line.Number}: expected \"audio | reference\": \"{line.Text}\"");
            }

            entries.Add(new ReferenceEntry(ResolvePath(line.Fields[0], baseDirectory), ResolvePath(line.Fields[1], baseDirectory)));
        }

        return entries;
    }
}
