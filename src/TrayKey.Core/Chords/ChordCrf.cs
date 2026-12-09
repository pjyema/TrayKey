// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;

namespace TrayKey.Core.Chords;

/// <summary>
/// The linear-chain CRF that goes with madmom's chord network, as the model's export writes it (<c>madmom-chords-crf.json</c>): the start potential
/// <c>pi</c>, the transition potentials <c>A</c> (row = from, column = to) and the final potential <c>tau</c>, over <see cref="ChordClasses"/>. The
/// frame scores
/// come from the network; <see cref="ChordOffline.Decode"/> reads these.
/// </summary>
public sealed class ChordCrf
{
    private readonly double[] start;
    private readonly double[] final;
    private readonly double[,] transitions;

    /// <summary>A CRF from its potentials; each array is copied.</summary>
    public ChordCrf(double[] start, double[,] transitions, double[] final)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(transitions);
        ArgumentNullException.ThrowIfNull(final);
        if (start.Length != ChordClasses.Count || final.Length != ChordClasses.Count
            || transitions.GetLength(0) != ChordClasses.Count || transitions.GetLength(1) != ChordClasses.Count)
        {
            throw new ArgumentException($"A chord CRF has {ChordClasses.Count} classes.");
        }

        this.start = [.. start];
        this.final = [.. final];
        this.transitions = (double[,])transitions.Clone();
    }

    /// <summary>The start potential of each class.</summary>
    public ReadOnlySpan<double> Start => start;

    /// <summary>The final potential of each class: it describes a song's end, which a whole file has.</summary>
    public ReadOnlySpan<double> Final => final;

    /// <summary>The potential of the chord <paramref name="from"/> being followed by <paramref name="to"/>.</summary>
    public double Transition(int from, int to) => transitions[from, to];

    /// <summary>Reads the model's JSON, refusing a file whose classes are not <see cref="ChordClasses.Labels"/> in that order.</summary>
    public static ChordCrf Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            string?[] labels = [.. root.GetProperty("labels").EnumerateArray().Select(label => label.GetString())];
            if (!labels.SequenceEqual(ChordClasses.Labels))
            {
                throw new InvalidDataException(
                    "The chord CRF's classes are not the 25 this app reads (the majors from A, the minors from A, then no chord).");
            }

            double[] startValues = ReadVector(root, "pi");
            double[] finalValues = ReadVector(root, "tau");
            double[] cells = [.. root.GetProperty("A").EnumerateArray().SelectMany(row => row.EnumerateArray().Select(cell => cell.GetDouble()))];
            if (cells.Length != ChordClasses.Count * ChordClasses.Count)
            {
                throw new InvalidDataException("The chord CRF's transitions are not 25 by 25.");
            }

            var transitionValues = new double[ChordClasses.Count, ChordClasses.Count];
            for (int cell = 0; cell < cells.Length; cell++)
            {
                transitionValues[cell / ChordClasses.Count, cell % ChordClasses.Count] = cells[cell];
            }

            return new ChordCrf(startValues, transitionValues, finalValues);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"The chord CRF file is not what the model's export writes: {exception.Message}", exception);
        }
    }

    /// <summary>Reads the model's JSON file.</summary>
    public static ChordCrf Load(string path) => Parse(File.ReadAllText(path));

    private static double[] ReadVector(JsonElement root, string name)
    {
        double[] values = [.. root.GetProperty(name).EnumerateArray().Select(value => value.GetDouble())];
        return values.Length == ChordClasses.Count
            ? values
            : throw new InvalidDataException($"The chord CRF's {name} does not have {ChordClasses.Count} values.");
    }
}
