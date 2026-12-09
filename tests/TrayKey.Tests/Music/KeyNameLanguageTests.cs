// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>
/// A key's name in the language of the person reading it: letters in English, fixed-do in Spanish.
/// The rows are written out by hand from Wikipedia's "Key signature names and translations", not
/// derived from the code they test.
/// </summary>
public class KeyNameLanguageTests
{
    // Index, the screen ("Si♭ menor"), the clipboard and Narrator (the accidental in words), the middle of a sentence
    // (the RAE writes a note's name in lower case in running text).
    [Theory]
    [InlineData(0, "Do mayor", "Do mayor", "do mayor")]
    [InlineData(1, "Re♭ mayor", "Re bemol mayor", "re♭ mayor")]
    [InlineData(2, "Re mayor", "Re mayor", "re mayor")]
    [InlineData(3, "Mi♭ mayor", "Mi bemol mayor", "mi♭ mayor")]
    [InlineData(4, "Mi mayor", "Mi mayor", "mi mayor")]
    [InlineData(5, "Fa mayor", "Fa mayor", "fa mayor")]
    [InlineData(6, "Fa♯ mayor", "Fa sostenido mayor", "fa♯ mayor")]
    [InlineData(7, "Sol mayor", "Sol mayor", "sol mayor")]
    [InlineData(8, "La♭ mayor", "La bemol mayor", "la♭ mayor")]
    [InlineData(9, "La mayor", "La mayor", "la mayor")]
    [InlineData(10, "Si♭ mayor", "Si bemol mayor", "si♭ mayor")]
    [InlineData(11, "Si mayor", "Si mayor", "si mayor")]
    [InlineData(12, "Do menor", "Do menor", "do menor")]
    [InlineData(13, "Do♯ menor", "Do sostenido menor", "do♯ menor")]
    [InlineData(14, "Re menor", "Re menor", "re menor")]
    [InlineData(15, "Mi♭ menor", "Mi bemol menor", "mi♭ menor")]
    [InlineData(16, "Mi menor", "Mi menor", "mi menor")]
    [InlineData(17, "Fa menor", "Fa menor", "fa menor")]
    [InlineData(18, "Fa♯ menor", "Fa sostenido menor", "fa♯ menor")]
    [InlineData(19, "Sol menor", "Sol menor", "sol menor")]
    [InlineData(20, "Sol♯ menor", "Sol sostenido menor", "sol♯ menor")]
    [InlineData(21, "La menor", "La menor", "la menor")]
    [InlineData(22, "Si♭ menor", "Si bemol menor", "si♭ menor")]
    [InlineData(23, "Si menor", "Si menor", "si menor")]
    public void Spanish_NamesEveryKeyWithFixedDo(int index, string display, string words, string inSentence)
    {
        KeyName name = KeyNames.Name(MusicalKey.FromIndex(index), KeyNameLanguage.Spanish);

        Assert.Equal(display, name.Display);
        Assert.Equal(words, name.Plain);
        Assert.Equal(words, name.Spoken);
        Assert.Equal(inSentence, name.InSentence);
    }

    [Theory]
    [InlineData(7, "Sol", null, "mayor")]
    [InlineData(6, "Fa", '♯', "mayor")]
    [InlineData(22, "Si", '♭', "menor")]
    public void Spanish_GivesThePartsTheTitleDrawsApart(int index, string tonic, char? accidental, string mode)
    {
        KeyName name = KeyNames.Name(MusicalKey.FromIndex(index), KeyNameLanguage.Spanish);

        Assert.Equal(tonic, name.Tonic);
        Assert.Equal(accidental, name.Accidental);
        Assert.Equal(mode, name.Mode);
    }

    [Fact]
    public void Spanish_KeepsTheKeysOwnSpelling_NeverRespelled()
    {
        // F sharp major is "Fa♯ mayor" whatever its enharmonic twin would be called, and B flat minor is "Si♭ menor".
        Assert.Equal("Fa♯ mayor", KeyNames.Name(KeyNotation.Parse("F♯ major"), KeyNameLanguage.Spanish).Display);
        Assert.Equal("Si♭ menor", KeyNames.Name(KeyNotation.Parse("A♯ minor"), KeyNameLanguage.Spanish).Display);
        Assert.Equal("Re♭ mayor", KeyNames.Name(KeyNotation.Parse("C♯ major"), KeyNameLanguage.Spanish).Display);
    }

    // English, written out by hand: the screen's form is what the app has always written ("D♭ major"), the clipboard's is
    // plain ASCII ("Db major"), and Narrator is given the accidental in words.
    [Theory]
    [InlineData(0, "C major", "C major", "C major")]
    [InlineData(1, "D♭ major", "Db major", "D flat major")]
    [InlineData(2, "D major", "D major", "D major")]
    [InlineData(3, "E♭ major", "Eb major", "E flat major")]
    [InlineData(4, "E major", "E major", "E major")]
    [InlineData(5, "F major", "F major", "F major")]
    [InlineData(6, "F♯ major", "F# major", "F sharp major")]
    [InlineData(7, "G major", "G major", "G major")]
    [InlineData(8, "A♭ major", "Ab major", "A flat major")]
    [InlineData(9, "A major", "A major", "A major")]
    [InlineData(10, "B♭ major", "Bb major", "B flat major")]
    [InlineData(11, "B major", "B major", "B major")]
    [InlineData(12, "C minor", "C minor", "C minor")]
    [InlineData(13, "C♯ minor", "C# minor", "C sharp minor")]
    [InlineData(14, "D minor", "D minor", "D minor")]
    [InlineData(15, "E♭ minor", "Eb minor", "E flat minor")]
    [InlineData(16, "E minor", "E minor", "E minor")]
    [InlineData(17, "F minor", "F minor", "F minor")]
    [InlineData(18, "F♯ minor", "F# minor", "F sharp minor")]
    [InlineData(19, "G minor", "G minor", "G minor")]
    [InlineData(20, "G♯ minor", "G# minor", "G sharp minor")]
    [InlineData(21, "A minor", "A minor", "A minor")]
    [InlineData(22, "B♭ minor", "Bb minor", "B flat minor")]
    [InlineData(23, "B minor", "B minor", "B minor")]
    public void English_NamesEveryKeyWithLetters_AsTheAppAlwaysDid(int index, string display, string plain, string spoken)
    {
        KeyName name = KeyNames.Name(MusicalKey.FromIndex(index), KeyNameLanguage.English);

        Assert.Equal(display, name.Display);
        Assert.Equal(plain, name.Plain);
        Assert.Equal(spoken, name.Spoken);
        Assert.Equal(display, name.InSentence);     // English writes a note's name the same in a sentence
        Assert.Equal(display, KeyNames.Musical(MusicalKey.FromIndex(index)));
        Assert.Equal(plain, KeyNames.Musical(MusicalKey.FromIndex(index), ascii: true));
    }

    [Fact]
    public void TheAccidental_IsTheSecondCharacterOfTheKeysOwnSpelling_InEveryLanguage()
    {
        foreach (KeyNameLanguage language in Enum.GetValues<KeyNameLanguage>())
        {
            foreach (MusicalKey key in MusicalKey.All())
            {
                string tonic = KeyNames.Tonic(key);

                Assert.Equal(tonic.Length > 1 ? tonic[1] : null, KeyNames.Name(key, language).Accidental);
            }
        }
    }

    [Fact]
    public void EveryLanguage_NamesAll24KeysDifferently()
    {
        foreach (KeyNameLanguage language in Enum.GetValues<KeyNameLanguage>())
        {
            string[] names = [.. MusicalKey.All().Select(key => KeyNames.Name(key, language).Display)];

            Assert.Equal(MusicalKey.Count, names.Distinct().Count());
        }
    }

    [Fact]
    public void ALanguageThatIsNotKnown_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => KeyNames.Name(MusicalKey.FromIndex(0), (KeyNameLanguage)99));
    }
}
