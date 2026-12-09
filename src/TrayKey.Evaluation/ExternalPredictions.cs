// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>Another tool's key predictions, read from a tab-separated file, so they can be scored with the same scorer and manifest as our own.
/// Each line is a track name followed by
/// fields, the last of which that reads as a key is the prediction: Mixed In Key and rekordbox exports as published for GiantSteps, or a
/// plain name and key, with keys as Camelot codes, "Am" or "A minor". Blank lines, <c>#</c> comments and header rows are skipped. A track
/// is looked up by its file name, then by that name with each trailing extension removed, ignoring case.</summary>
public sealed class ExternalPredictions
{
    private readonly Dictionary<string, MusicalKey> byName;
    private readonly Dictionary<string, MusicalKey> byStrippedName;

    private ExternalPredictions(
        Dictionary<string, MusicalKey> byName, Dictionary<string, MusicalKey> byStrippedName, int skippedLines)
    {
        this.byName = byName;
        this.byStrippedName = byStrippedName;
        SkippedLines = skippedLines;
    }

    public int Count => byName.Count;

    /// <summary>Lines that were neither blank, a comment, nor a track with a readable key.</summary>
    public int SkippedLines { get; }

    /// <summary>Reads predictions from <paramref name="lines"/>. A track named twice keeps its last prediction.</summary>
    public static ExternalPredictions Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var byName = new Dictionary<string, MusicalKey>(StringComparer.OrdinalIgnoreCase);
        var byStrippedName = new Dictionary<string, MusicalKey>(StringComparer.OrdinalIgnoreCase);
        int skipped = 0;

        foreach (ManifestLine line in ReferenceManifest.Lines(lines))
        {
            IReadOnlyList<string> fields = line.Fields;
            MusicalKey? key = null;
            for (int i = fields.Count - 1; i >= 1 && key is null; i--)
            {
                if (KeyNotation.TryParse(fields[i], out MusicalKey parsed))
                {
                    key = parsed;
                }
            }

            string name = Path.GetFileName(fields[0].Trim('"'));
            if (key is null || name.Length == 0)
            {
                skipped++;
                continue;
            }

            byName[name] = key.Value;

            // Also under the name with each trailing extension removed, so a prediction for
            // "song.mp3" finds the track "song.flac". Exact names always win over these.
            for (int dot = name.LastIndexOf('.'); dot > 0; dot = name.LastIndexOf('.'))
            {
                name = name[..dot];
                byStrippedName.TryAdd(name, key.Value);
            }
        }

        return new ExternalPredictions(byName, byStrippedName, skipped);
    }

    public bool TryGet(string trackFileName, out MusicalKey key)
    {
        string candidate = Path.GetFileName(trackFileName);
        while (candidate.Length > 0)
        {
            if (byName.TryGetValue(candidate, out key) || byStrippedName.TryGetValue(candidate, out key))
            {
                return true;
            }

            int dot = candidate.LastIndexOf('.');
            if (dot <= 0)
            {
                break;
            }

            candidate = candidate[..dot];
        }

        key = default;
        return false;
    }
}
