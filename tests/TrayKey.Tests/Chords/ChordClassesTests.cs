// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;

namespace TrayKey.Tests;

/// <summary>The classes madmom's chord model speaks in, and the CRF file that goes with them.</summary>
public class ChordClassesTests
{
    private const int K = ChordClasses.Count;

    /// <summary>A CRF with made-up potentials: random transitions that favour staying, and a start potential.</summary>
    private static ChordCrf RandomCrf(int seed)
    {
        var random = new Random(seed);
        var start = new double[K];
        var final = new double[K];
        var transitions = new double[K, K];
        for (int from = 0; from < K; from++)
        {
            start[from] = random.NextDouble() - 0.5;
            final[from] = random.NextDouble() - 0.5;
            for (int to = 0; to < K; to++)
            {
                transitions[from, to] = (from == to ? 1.5 : 0.0) + (random.NextDouble() * 2.0) - 1.5;
            }
        }

        return new ChordCrf(start, transitions, final);
    }

    /// <summary>The file madmom-chords-crf.json holds: the labels, pi, A (row = from, column = to) and tau.</summary>
    private static string ToJson(ChordCrf crf) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["labels"] = ChordClasses.Labels,
        ["pi"] = crf.Start.ToArray(),
        ["A"] = Enumerable.Range(0, K).Select(from => Enumerable.Range(0, K).Select(to => crf.Transition(from, to)).ToArray()).ToArray(),
        ["tau"] = crf.Final.ToArray(),
    });

    [Fact]
    public void TheClasses_AreMadmomsOrder_MajorsFromA_MinorsFromA_ThenNoChord()
    {
        Assert.Equal(25, ChordClasses.Count);
        Assert.Equal(24, ChordClasses.NoChord);
        Assert.Equal(new Chord(9, ChordQuality.Major), ChordClasses.ToChord(0));      // A
        Assert.Equal(new Chord(10, ChordQuality.Major), ChordClasses.ToChord(1));     // A#
        Assert.Equal(new Chord(8, ChordQuality.Major), ChordClasses.ToChord(11));     // G#
        Assert.Equal(new Chord(9, ChordQuality.Minor), ChordClasses.ToChord(12));     // Am
        Assert.Equal(new Chord(8, ChordQuality.Minor), ChordClasses.ToChord(23));     // G#m
        Assert.Null(ChordClasses.ToChord(24));
        Assert.All(
            Enumerable.Range(0, Chord.Count),
            index => Assert.Equal(Chord.FromIndex(index), ChordClasses.ToChord(ChordClasses.FromChord(Chord.FromIndex(index)))));
        Assert.Equal(ChordClasses.NoChord, ChordClasses.FromChord(null));
        Assert.Equal(
            ["A:maj", "A#:maj", "B:maj", "C:maj", "C#:maj", "D:maj", "D#:maj", "E:maj", "F:maj", "F#:maj", "G:maj", "G#:maj"],
            ChordClasses.Labels.Take(12));
        Assert.Equal("N", ChordClasses.Labels[24]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(25)]
    public void AClassOutsideTheTwentyFive_IsRefused(int index) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ChordClasses.ToChord(index));

    [Fact]
    public void ACrfInJson_ReadsBackToTheNumbersItWasMadeFrom_AndRefusesAnotherClassOrder()
    {
        ChordCrf crf = RandomCrf(1);
        string json = ToJson(crf);

        ChordCrf back = ChordCrf.Parse(json);

        Assert.Equal(crf.Start.ToArray(), back.Start.ToArray());
        Assert.Equal(crf.Final.ToArray(), back.Final.ToArray());
        Assert.All(Enumerable.Range(0, K * K), cell => Assert.Equal(crf.Transition(cell / K, cell % K), back.Transition(cell / K, cell % K)));

        string reordered = json.Replace("\"A:maj\"", "\"Bb:maj\"", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => ChordCrf.Parse(reordered));
        Assert.Throws<InvalidDataException>(() => ChordCrf.Parse("{\"labels\": []}"));
    }
}
