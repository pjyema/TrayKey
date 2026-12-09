// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;

namespace TrayKey.KeyDetection;

/// <summary>Maps S-KEY's own 24 output classes onto this project's canonical key ordering. S-KEY's order is <b>not</b> the obvious one: its labels
/// run A, Bb, B, C, ... for the majors (indices 0-11) but B, C, C#, D, ... for the minors (12-23), a two-semitone offset between the
/// halves and not relative-minor pairing, so assuming <c>index + 12</c> is the relative minor gives plausible output that is wrong by a
/// third. The ordering is therefore never hardcoded: it is read from the <c>skey-keys.json</c> that ships beside the model and validated
/// to cover all 24 keys exactly once.</summary>
public static class SKeyLabelMap
{
    /// <summary>Reads <c>skey-keys.json</c> (or another model's label file of the same shape, such as <c>madmom-key-keys.json</c>) and returns, for
    /// each model output index, the canonical
    /// <see cref="MusicalKey.Index"/>.</summary>
    public static int[] Load(string labelsPath, string model = "S-KEY") => FromBytes(ReadFile(labelsPath, model), labelsPath, model);

    /// <summary>The bytes of a label file, or the same <see cref="FileNotFoundException"/> every loader of one gives.</summary>
    public static byte[] ReadFile(string labelsPath, string model = "S-KEY") =>
        File.Exists(labelsPath)
            ? File.ReadAllBytes(labelsPath)
            : throw new FileNotFoundException($"{model} label file not found at '{labelsPath}'. Run models/fetch-models.ps1.", labelsPath);

    /// <summary>The same from the bytes of the label file, which <paramref name="source"/> names in a message.</summary>
    public static int[] FromBytes(byte[] labelsJson, string source, string model = "S-KEY")
    {
        ArgumentNullException.ThrowIfNull(labelsJson);
        string[] labels = JsonSerializer.Deserialize<string[]>(KnownModels.Text(labelsJson))
            ?? throw new InvalidDataException($"'{source}' did not contain a JSON array of key names.");

        return Build(labels, model);
    }

    /// <summary>Builds the mapping from already-loaded label strings.</summary>
    public static int[] Build(IReadOnlyList<string> labels, string model = "S-KEY")
    {
        ArgumentNullException.ThrowIfNull(labels);
        if (labels.Count != MusicalKey.Count)
        {
            throw new InvalidDataException(
                $"Expected {MusicalKey.Count} {model} labels, got {labels.Count}.");
        }

        var map = new int[MusicalKey.Count];
        var seen = new bool[MusicalKey.Count];

        for (int modelIndex = 0; modelIndex < labels.Count; modelIndex++)
        {
            MusicalKey key = Parse(labels[modelIndex]);
            if (seen[key.Index])
            {
                throw new InvalidDataException(
                    $"{model} labels contain '{key.Name}' more than once; the mapping would be ambiguous.");
            }

            seen[key.Index] = true;
            map[modelIndex] = key.Index;
        }

        return map;
    }

    /// <summary>Parses a label such as "Bb Major" or "C# minor".</summary>
    /// <remarks>
    /// Stricter than <see cref="KeyNotation.TryParse"/> on purpose: the model's own labels always
    /// spell the mode out, so anything else means the label file is not what we think it is.
    /// </remarks>
    public static MusicalKey Parse(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);

        string[] parts = label.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            throw new InvalidDataException($"Cannot parse key label '{label}': expected '<tonic> <mode>'.");
        }

        if (!KeyNotation.TryParsePitchClass(parts[0], out int pitchClass))
        {
            throw new InvalidDataException($"Cannot parse key label '{label}': unknown tonic '{parts[0]}'.");
        }

        KeyMode mode = parts[1].ToLowerInvariant() switch
        {
            "major" or "maj" => KeyMode.Major,
            "minor" or "min" => KeyMode.Minor,
            _ => throw new InvalidDataException($"Cannot parse key label '{label}': unknown mode '{parts[1]}'."),
        };

        return new MusicalKey(pitchClass, mode);
    }
}
