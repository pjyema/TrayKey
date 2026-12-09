// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// S-KEY's class order is the single easiest thing in this project to get quietly wrong, so it is
/// tested against the real ordering rather than only against the parser.
/// </summary>
public class SKeyLabelMapTests
{
    /// <summary>
    /// The exact contents of <c>skey-keys.json</c> as published with the model. Note that the
    /// majors start at A and the minors start at B - the two halves are a whole tone apart, and
    /// index+12 is NOT the relative minor.
    /// </summary>
    private static readonly string[] PublishedLabels =
    [
        "A Major", "Bb Major", "B Major", "C Major", "C# Major", "D Major",
        "D# Major", "E Major", "F Major", "F# Major", "G Major", "G# Major",
        "B minor", "C minor", "C# minor", "D minor", "D# minor", "E minor",
        "F minor", "F# minor", "G minor", "G# minor", "A minor", "Bb minor",
    ];

    [Fact]
    public void Build_MapsEveryModelClassToADistinctCanonicalKey()
    {
        int[] map = SKeyLabelMap.Build(PublishedLabels);

        Assert.Equal(MusicalKey.Count, map.Length);
        Assert.Equal(MusicalKey.Count, map.Distinct().Count());
        Assert.All(map, index => Assert.InRange(index, 0, MusicalKey.Count - 1));
    }

    [Fact]
    public void Build_PlacesTheKnownAnchorsWhereTheyBelong()
    {
        int[] map = SKeyLabelMap.Build(PublishedLabels);

        // Model index 0 is "A Major", index 3 is "C Major", index 22 is "A minor".
        Assert.Equal(new MusicalKey(9, KeyMode.Major).Index, map[0]);
        Assert.Equal(new MusicalKey(0, KeyMode.Major).Index, map[3]);
        Assert.Equal(new MusicalKey(9, KeyMode.Minor).Index, map[22]);
    }

    [Fact]
    public void Build_DoesNotPairRelativeKeysTwelveApart()
    {
        // Guards the specific wrong assumption: if someone "simplifies" the map to index+12,
        // this is the test that fails. Model index 0 is A major, whose relative minor is F# minor;
        // model index 12 is B minor, which is not it.
        int[] map = SKeyLabelMap.Build(PublishedLabels);

        MusicalKey majorAtZero = MusicalKey.FromIndex(map[0]);
        MusicalKey minorAtTwelve = MusicalKey.FromIndex(map[12]);

        Assert.NotEqual(majorAtZero.Relative, minorAtTwelve);
    }

    [Theory]
    [InlineData("C Major", 0, KeyMode.Major)]
    [InlineData("Bb Major", 10, KeyMode.Major)]
    [InlineData("A# minor", 10, KeyMode.Minor)]
    [InlineData("F# minor", 6, KeyMode.Minor)]
    [InlineData("  Db   maj  ", 1, KeyMode.Major)]
    public void Parse_HandlesTheSpellingsTheModelAndItsNeighboursUse(
        string label, int expectedPitchClass, KeyMode expectedMode)
    {
        MusicalKey key = SKeyLabelMap.Parse(label);

        Assert.Equal(new MusicalKey(expectedPitchClass, expectedMode), key);
    }

    [Theory]
    [InlineData("H Major")]
    [InlineData("C Lydian")]
    [InlineData("C")]
    [InlineData("C Major Seventh")]
    public void Parse_RejectsLabelsItCannotInterpret(string label) =>
        Assert.Throws<InvalidDataException>(() => SKeyLabelMap.Parse(label));

    [Fact]
    public void Build_RejectsTheWrongNumberOfLabels() =>
        Assert.Throws<InvalidDataException>(() => SKeyLabelMap.Build(PublishedLabels[..23]));

    [Fact]
    public void Build_RejectsDuplicateKeys()
    {
        string[] duplicated = [.. PublishedLabels];
        duplicated[1] = duplicated[0];

        Assert.Throws<InvalidDataException>(() => SKeyLabelMap.Build(duplicated));
    }

    [Fact]
    public void FromBytes_ReadsTheFileAsTheLoaderDoes_AByteOrderMarkIncluded()
    {
        byte[] json = System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(PublishedLabels));
        byte[] withMark = [0xEF, 0xBB, 0xBF, .. json];

        Assert.Equal(SKeyLabelMap.Build(PublishedLabels), SKeyLabelMap.FromBytes(json, "labels.json"));
        Assert.Equal(SKeyLabelMap.Build(PublishedLabels), SKeyLabelMap.FromBytes(withMark, "labels.json"));
    }

    [Fact]
    public void FromBytes_NamesTheSourceWhenTheJsonIsNotAList()
    {
        var failure = Assert.Throws<InvalidDataException>(() => SKeyLabelMap.FromBytes("null"u8.ToArray(), "madmom-key-keys.json"));

        Assert.Contains("madmom-key-keys.json", failure.Message, StringComparison.Ordinal);
    }
}
