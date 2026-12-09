// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;

namespace TrayKey.Cli.Scoring;

/// <summary>The shared part of <c>--eval &lt;manifest&gt; --beats --score &lt;folder&gt;</c>: a manifest of <c>audio | reference</c> lines
/// and a folder of another tool's files, one for each track and named like its audio (with or without the extension). Each pair is scored
/// by the caller's function; no audio is read and no detector runs, so it needs no model.</summary>
internal static class FolderScoring
{
    /// <summary>Scores each track of <paramref name="manifestPath"/> from its reference lines and the other tool's file in
    /// <paramref name="folder"/> (the first of <paramref name="extensions"/> that exists), and prints a table headed by
    /// <paramref name="header"/>, ending in "Track".</summary>
    public static FolderScoringResult<TScore> Run<TScore>(
        string manifestPath,
        string folder,
        string kind,
        string[] extensions,
        string header,
        Func<IReadOnlyList<string>, IReadOnlyList<string>, TScore> score,
        Func<TScore, string> row)
    {
        if (!File.Exists(manifestPath) || !Directory.Exists(folder))
        {
            Console.Error.WriteLine($"Not found: {(File.Exists(manifestPath) ? folder : manifestPath)}");
            return Failed<TScore>(2);
        }

        IReadOnlyList<ReferenceEntry> entries;
        try
        {
            entries = ReferenceManifest.Parse(File.ReadLines(manifestPath), Path.GetDirectoryName(Path.GetFullPath(manifestPath))!);
        }
        catch (FormatException exception)
        {
            Console.Error.WriteLine($"{manifestPath}: {exception.Message}");
            return Failed<TScore>(2);
        }

        Dictionary<string, string> files = FilesByName(folder, extensions);
        string source = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        Console.WriteLine($"Scoring {source}: {files.Count} {kind} file(s) against {entries.Count} track(s) of {Path.GetFileName(manifestPath)}");
        Console.WriteLine();
        Console.WriteLine(header);

        var scored = new List<TrackScore<TScore>>();
        var missing = new List<string>();
        foreach (ReferenceEntry entry in entries)
        {
            string name = Path.GetFileName(entry.AudioPath);
            if (Find(files, name) is not { } estimatePath)
            {
                missing.Add(name);
                continue;
            }

            try
            {
                TScore result = score([.. File.ReadLines(entry.ReferencePath)], [.. File.ReadLines(estimatePath)]);
                scored.Add(new TrackScore<TScore>(name, result));
                Console.WriteLine($"{row(result)}  {name}");
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"{name}: {exception.Message}");
                return Failed<TScore>(2);
            }
        }

        if (missing.Count > 0)
        {
            string names = string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? ", ..." : string.Empty);
            Console.Error.WriteLine($"No {kind} file for {missing.Count} track(s), left out of the scores: {names}");
        }

        if (scored.Count == 0)
        {
            Console.Error.WriteLine($"Nothing to score: no track matched a {kind} file by name.");
            return Failed<TScore>(3);
        }

        Console.WriteLine();
        return new FolderScoringResult<TScore>(0, scored, source);
    }

    private static FolderScoringResult<TScore> Failed<TScore>(int exitCode) => new(exitCode, [], string.Empty);

    /// <summary>The files of the folder by name without their extension, an earlier extension winning over a later one for the same name.</summary>
    private static Dictionary<string, string> FilesByName(string folder, string[] extensions)
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string extension in extensions)
        {
            // Windows' wildcard "*.beats" also matches "a.beatsx": the extension is checked again.
            foreach (string path in Directory.EnumerateFiles(folder, "*" + extension).Where(path => Path.GetExtension(path).Equals(extension,
                StringComparison.OrdinalIgnoreCase)))
            {
                files.TryAdd(Path.GetFileNameWithoutExtension(path), path);
            }
        }

        return files;
    }

    /// <summary>The file for a track: named like the audio with or without its extension (<c>song.flac</c> finds <c>song.beats</c> and
    /// <c>song.flac.beats</c>).</summary>
    private static string? Find(Dictionary<string, string> files, string audioName)
    {
        if (files.TryGetValue(audioName, out string? exact))
        {
            return exact;
        }

        return files.TryGetValue(Path.GetFileNameWithoutExtension(audioName), out string? stripped) ? stripped : null;
    }
}
