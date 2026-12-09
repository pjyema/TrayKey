// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class KeyNamesAccidentalsTests
{
    public static TheoryData<int, bool> EveryKeyBothWays()
    {
        var data = new TheoryData<int, bool>();
        for (int index = 0; index < MusicalKey.Count; index++)
        {
            data.Add(index, false);
            data.Add(index, true);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryKeyBothWays))]
    public void EveryNameWritten_IsReadBackAsTheSameKey(int index, bool ascii)
    {
        MusicalKey key = MusicalKey.FromIndex(index);
        foreach (Accidentals accidentals in Enum.GetValues<Accidentals>())
        {
            string written = KeyNames.Musical(key, ascii, accidentals);
            Assert.True(KeyNotation.TryParse(written, out MusicalKey read), written);
            Assert.Equal(key, read);

            string chord = KeyNames.ChordName(key, ascii, accidentals);
            Assert.True(KeyNotation.TryParse(chord, out read), chord);
            Assert.Equal(key, read);
        }
    }

    // Today's spelling of all 24 keys, copied from the output before the setting existed.
    [Fact]
    public void Automatic_IsTodaysSpellingOfAll24Keys()
    {
        string[] majors = ["C", "D♭", "D", "E♭", "E", "F", "F♯", "G", "A♭", "A", "B♭", "B"];
        string[] minors = ["C", "C♯", "D", "E♭", "E", "F", "F♯", "G", "G♯", "A", "B♭", "B"];
        for (int pitch = 0; pitch < 12; pitch++)
        {
            Assert.Equal(majors[pitch], KeyNames.Tonic(new MusicalKey(pitch, KeyMode.Major)));
            Assert.Equal(minors[pitch], KeyNames.Tonic(new MusicalKey(pitch, KeyMode.Minor)));
            Assert.Equal(majors[pitch], KeyNames.Tonic(new MusicalKey(pitch, KeyMode.Major), accidentals: Accidentals.Automatic));
        }
    }

    [Fact]
    public void Sharps_NeverWriteAFlat_AndFlatsNeverASharp()
    {
        for (int index = 0; index < MusicalKey.Count; index++)
        {
            MusicalKey key = MusicalKey.FromIndex(index);
            foreach (bool ascii in new[] { false, true })
            {
                string sharp = KeyNames.Musical(key, ascii, Accidentals.Sharps) + KeyNames.ChordName(key, ascii, Accidentals.Sharps);
                string flat = KeyNames.Musical(key, ascii, Accidentals.Flats) + KeyNames.ChordName(key, ascii, Accidentals.Flats);
                Assert.DoesNotContain('♭', sharp);
                Assert.DoesNotContain("Db", sharp);
                Assert.DoesNotContain("Eb", sharp);
                Assert.DoesNotContain("Gb", sharp);
                Assert.DoesNotContain("Ab", sharp);
                Assert.DoesNotContain("Bb", sharp);
                Assert.DoesNotContain('♯', flat);
                Assert.DoesNotContain('#', flat);
            }

            foreach (string name in KeyNames.NoteNames(key, ascii: false, Accidentals.Sharps))
            {
                Assert.DoesNotContain('♭', name);
            }

            foreach (string name in KeyNames.NoteNames(key, ascii: false, Accidentals.Flats))
            {
                Assert.DoesNotContain('♯', name);
            }
        }
    }

    [Fact]
    public void TheSpanishNames_FollowTheSetting()
    {
        var cSharpMinor = new MusicalKey(1, KeyMode.Minor);
        Assert.Equal("Re♭ menor", KeyNames.Name(cSharpMinor, KeyNameLanguage.Spanish, Accidentals.Flats).Display);
        Assert.DoesNotContain("Do♯", KeyNames.Name(cSharpMinor, KeyNameLanguage.Spanish, Accidentals.Flats).Display);
        Assert.Equal("Do♯ menor", KeyNames.Name(cSharpMinor, KeyNameLanguage.Spanish, Accidentals.Sharps).Display);
    }

    [Fact]
    public void CodesOnTheWheels_DoNotChange()
    {
        var key = new MusicalKey(1, KeyMode.Minor);
        Assert.Equal(KeyNames.Code(key, KeyNotationStyle.Camelot), KeyNames.Code(key, KeyNotationStyle.Camelot, accidentals: Accidentals.Flats));
    }
}
