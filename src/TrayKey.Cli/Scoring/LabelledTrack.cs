// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.Evaluation;
using FilePath = System.IO.Path;      // the record has a property called Path

namespace TrayKey.Cli.Scoring;

/// <summary>A track of an evaluation with what is known of it: its key and its tempo, either of which may be missing.</summary>
internal sealed record LabelledTrack(string Path, MusicalKey? Key, double? Bpm)
{
    /// <summary>The file's name without its folder or extension.</summary>
    public string Name => FilePath.GetFileNameWithoutExtension(Path);

    /// <summary>The name of the folder the file is in, which is the genre in GTZAN and Ballroom.</summary>
    public string? FolderName => FilePath.GetFileName(FilePath.GetDirectoryName(FilePath.GetFullPath(Path)));

    /// <summary>
    /// The labelled tracks of a folder (their keys read from their names, or from their tags with <paramref name="fromTags"/>) or of a manifest,
    /// and how many files or lines had no label. <c>null</c>, having said why, when the path is no use.
    /// </summary>
    public static List<LabelledTrack>? Discover(string path, out int unlabelled, bool fromTags = false)
    {
        unlabelled = 0;
        var tracks = new List<LabelledTrack>();

        if (Directory.Exists(path))
        {
            foreach (string file in Directory
                         .EnumerateFiles(path, "*", SearchOption.AllDirectories)
                         .Where(f => AudioFileMonoSource.SupportedExtensions.Contains(FilePath.GetExtension(f)))
                         .Order(StringComparer.OrdinalIgnoreCase))
            {
                string name = FilePath.GetFileName(file);
                double? bpm = TrackLabel.TryParseBpm(name, out double parsedBpm) ? parsedBpm : null;

                // --labels tags: the key the file's tag gives (KeyNotation reads musical, Camelot and Open Key alike).
                MusicalKey key = default;
                bool labelled = fromTags
                    ? OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240) && KeyNotation.TryParse(AudioTags.InitialKey(file), out key)
                    : TrackLabel.TryParseFileName(name, out key);
                if (labelled)
                {
                    tracks.Add(new LabelledTrack(file, key, bpm));
                }
                else
                {
                    unlabelled++;
                }
            }

            return tracks;
        }

        if (fromTags)
        {
            Console.Error.WriteLine("--labels tags reads a folder's files; a manifest carries its own labels.");
            return null;
        }

        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"Not found: {path}");
            return null;
        }

        // A manifest: "<path> | <key>" or "<path> | <key> | <bpm>" per line (tab and ';' also separate), paths relative to the manifest.
        // The key field may be "-" for a tempo-only track (tools/datasets/*.ps1 write that).
        string baseDirectory = FilePath.GetDirectoryName(FilePath.GetFullPath(path)) ?? ".";
        foreach (ManifestLine line in ReferenceManifest.Lines(File.ReadLines(path)))
        {
            string[] fields = [.. line.Fields];
            double? bpm = null;
            if (fields.Length >= 3 && double.TryParse(fields[^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedBpm))
            {
                bpm = parsedBpm;
                fields = fields[..^1];
            }

            if (fields.Length < 2)
            {
                Console.Error.WriteLine($"{path}:{line.Number}: expected \"<path> | <key> [| <bpm>]\", skipping.");
                unlabelled++;
                continue;
            }

            string keyField = fields[^1];
            MusicalKey? key = null;
            if (keyField != "-")
            {
                if (!KeyNotation.TryParse(keyField, out MusicalKey parsedKey))
                {
                    Console.Error.WriteLine($"{path}:{line.Number}: expected \"<path> | <key> [| <bpm>]\", skipping.");
                    unlabelled++;
                    continue;
                }

                key = parsedKey;
            }

            if (key is null && bpm is null)
            {
                Console.Error.WriteLine($"{path}:{line.Number}: neither a key nor a BPM to score, skipping.");
                unlabelled++;
                continue;
            }

            string trackPath = ReferenceManifest.ResolvePath(string.Join("|", fields[..^1]), baseDirectory);
            tracks.Add(new LabelledTrack(trackPath, key, bpm));
        }

        return tracks;
    }
}
