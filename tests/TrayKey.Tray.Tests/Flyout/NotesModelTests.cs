// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

public class NotesModelTests
{
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");
    private static readonly MusicalKey AFlatMajor = KeyNotation.Parse("Ab major");

    private static PitchProfile Profile(params double[] energies)
    {
        Assert.True(PitchProfile.TryCreate(energies, out PitchProfile? profile));
        return profile!;
    }

    // C  C#  D  D#  E  F  F#  G  G#  A  A#  B
    private static readonly PitchProfile AMinorMusic = Profile(0.55, 0.05, 0.5, 0.06, 0.95, 0.4, 0.05, 0.5, 0.28, 1.0, 0.06, 0.45);

    [Fact]
    public void ThereAreTwelveBars_CFirst_WhateverIsKnown()
    {
        Assert.Equal(12, NotesModel.Bars(null, null).Count);
        Assert.Equal(12, NotesModel.Bars(AMinorMusic, AMinor).Count);
        Assert.Equal("C", NotesModel.Bars(AMinorMusic, AMinor)[0].Label);
        Assert.Equal("B", NotesModel.Bars(AMinorMusic, AMinor)[11].Label);
    }

    [Fact]
    public void TheBarsAreAsTallAsTheNotesWereHeard()
    {
        IReadOnlyList<NoteBar> bars = NotesModel.Bars(AMinorMusic, AMinor);

        Assert.Equal(1f, bars[9].Strength);            // A
        Assert.Equal(0.95f, bars[4].Strength);         // E
        Assert.Equal(0.28f, bars[8].Strength, precision: 5);   // G sharp
    }

    [Fact]
    public void TheNotesOfTheScaleAreMarked_AndOnlyThoseNotes()
    {
        IReadOnlyList<NoteBar> bars = NotesModel.Bars(AMinorMusic, AMinor);

        // A minor: A B C D E F G.
        Assert.Equal([0, 2, 4, 5, 7, 9, 11], bars.Select((bar, pitchClass) => (bar, pitchClass)).Where(x => x.bar.InScale).Select(x => x.pitchClass));
    }

    [Fact]
    public void ALoudNoteOutsideTheScale_IsShownLoudAndUnmarked()
    {
        // The raised seventh of A minor: heard, and not in the scale. That is the information the view exists for.
        NoteBar gSharp = NotesModel.Bars(AMinorMusic, AMinor)[8];

        Assert.False(gSharp.InScale);
        Assert.True(gSharp.Strength > 0.25f);
    }

    [Fact]
    public void ExactlyOneBarIsTheTonic()
    {
        IReadOnlyList<NoteBar> bars = NotesModel.Bars(AMinorMusic, AMinor);

        NoteBar tonic = Assert.Single(bars, bar => bar.IsTonic);
        Assert.Equal("A", tonic.Label);
    }

    [Fact]
    public void TheLabelsAreSpelledTheWayTheKeyWouldSpellThem()
    {
        Assert.Equal("B♭", NotesModel.Bars(AMinorMusic, AFlatMajor)[10].Label);
        Assert.Equal("A♯", NotesModel.Bars(AMinorMusic, AMinor)[10].Label);
    }

    [Fact]
    public void WithNoKey_NothingIsPickedOut_ButTheNotesAreStillShown()
    {
        IReadOnlyList<NoteBar> bars = NotesModel.Bars(AMinorMusic, null);

        Assert.All(bars, bar => Assert.True(bar.InScale));
        Assert.All(bars, bar => Assert.False(bar.IsTonic));
        Assert.Equal(1f, bars[9].Strength);
    }

    [Fact]
    public void WithNoNotesHeard_EveryBarIsEmpty()
    {
        Assert.All(NotesModel.Bars(null, AMinor), bar => Assert.Equal(0f, bar.Strength));
    }

    [Fact]
    public void ForAScreenReader_TheLoudestNotesAreNamed_LoudestFirst()
    {
        Assert.Equal("Notes heard: A, E, C and D are strongest.", NotesModel.Describe(AMinorMusic, AMinor));
    }

    [Fact]
    public void ForAScreenReader_ANoteIsNamedInTheKeysOwnSpelling()
    {
        PitchProfile profile = Profile(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0);   // B flat alone

        Assert.Equal("Notes heard: B♭ is strongest.", NotesModel.Describe(profile, AFlatMajor));
    }

    [Fact]
    public void ForAScreenReader_NoMoreThanFourNotesAreNamed()
    {
        PitchProfile flat = Profile(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);

        Assert.Equal("Notes heard: C, C♯, D and D♯ are strongest.", NotesModel.Describe(flat, AMinor));
    }

    [Fact]
    public void ForAScreenReader_ANoteUnderHalfAsLoudAsTheLoudest_IsLeftOut()
    {
        PitchProfile profile = Profile(1, 0, 0.49, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        Assert.Equal("Notes heard: C is strongest.", NotesModel.Describe(profile, AMinor));
    }

    [Fact]
    public void ForAScreenReader_NoProfileSaysSo()
    {
        Assert.Equal("No notes heard yet.", NotesModel.Describe(null, AMinor));
    }
}
