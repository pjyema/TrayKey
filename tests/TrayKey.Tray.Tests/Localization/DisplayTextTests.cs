// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

public class DisplayTextTests
{
    private static readonly MusicalKey AMinor = new(9, KeyMode.Minor);
    private static readonly MusicalKey AFlatMajor = new(8, KeyMode.Major);

    private static KeyEstimate Key(MusicalKey key, bool settled = true) => new(key, 0.9, 0.95, settled, EvidenceSeconds: settled ? 15 : 3);

    private static TempoEstimate Tempo(double bpm, bool settled = true) => new(bpm, 0.9, settled, EvidenceSeconds: settled ? 15 : 3);

    private static ListeningReading Reading(ListeningState state, KeyEstimate? key = null, TempoEstimate? tempo = null) =>
        new(state, key, KeyRaw: null, tempo, TempoRaw: null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero,
            StartedNewSegment: false, TimeSpan.FromSeconds(2.5));

    private static readonly CaptureStatus Capturing = new(true, "Speakers", CaptureProblem.None);

    [Fact]
    public void Summary_ListsKeyCamelotAndTempo()
    {
        Assert.Equal("A minor · 8A · 128 BPM", DisplayText.Summary(Key(AMinor), Tempo(128), KeyNotationStyle.Camelot));
    }

    [Fact]
    public void Summary_MarksWhatIsNotYetSettled_WithAQuestionMark()
    {
        Assert.Equal("A minor? · 8A · 128 BPM?", DisplayText.Summary(Key(AMinor, settled: false), Tempo(128, settled: false),
            KeyNotationStyle.Camelot));
    }

    [Fact]
    public void Summary_SaysOnlyWhatIsKnown()
    {
        Assert.Equal("A minor · 8A", DisplayText.Summary(Key(AMinor), null, KeyNotationStyle.Camelot));
        Assert.Equal("90 BPM", DisplayText.Summary(null, Tempo(90), KeyNotationStyle.Camelot));
        Assert.Equal(string.Empty, DisplayText.Summary(null, null, KeyNotationStyle.Camelot));
    }

    [Fact]
    public void OnScreen_AFlatKeyIsSpelledWithAFlatSign_AndTheClipboardWithALetter()
    {
        Assert.Equal("A♭ major", DisplayText.KeyName(AFlatMajor));
        Assert.Equal("Ab major (4B), 127.6 BPM", DisplayText.ForClipboard(Key(AFlatMajor), Tempo(127.6), KeyNotationStyle.Camelot));
    }

    [Fact]
    public void UnderFlats_ASharpKeyIsWrittenWithFlats_OnScreenAndOnTheClipboard()
    {
        var cSharpMinor = new MusicalKey(1, KeyMode.Minor);

        Assert.Equal("D♭ minor", DisplayText.KeyName(cSharpMinor, Accidentals.Flats));
        Assert.Equal("D♭m", DisplayText.Code(cSharpMinor, KeyNotationStyle.Musical, Accidentals.Flats));
        Assert.Equal("Db minor, 120.0 BPM", DisplayText.ForClipboard(Key(cSharpMinor), Tempo(120), KeyNotationStyle.Musical, Accidentals.Flats));
        Assert.Equal("C♯ minor", DisplayText.KeyName(cSharpMinor));
    }

    [Fact]
    public void TheClipboardText_IsPlainAscii_SoAnyAppTakesIt()
    {
        foreach (MusicalKey key in MusicalKey.All())
        {
            Assert.All(DisplayText.ForClipboard(Key(key), Tempo(120), KeyNotationStyle.Camelot), c => Assert.True(c < 128, $"{key.Name}: {c}"));
        }
    }

    [Fact]
    public void ForClipboard_IsEmpty_WhenNothingIsKnown()
    {
        Assert.Equal(string.Empty, DisplayText.ForClipboard(null, null, KeyNotationStyle.Camelot));
    }

    [Theory]
    [InlineData(127.6, true, "128 BPM")]
    [InlineData(127.4, true, "127 BPM")]
    [InlineData(90, false, "90 BPM?")]
    public void Bpm_IsWholeNumbers_WithAQuestionMarkUntilSettled(double bpm, bool settled, string expected)
    {
        Assert.Equal(expected, DisplayText.Bpm(Tempo(bpm, settled)));
    }

    [Fact]
    public void MixesWith_ListsTheNeighboursOnTheWheel_AndTheRelative()
    {
        Assert.Equal("Mixes with 9A  7A  8B", DisplayText.MixesWith(AMinor, KeyNotationStyle.Camelot));
        Assert.Equal("Mixes with 5B  3B  4A", DisplayText.MixesWith(AFlatMajor, KeyNotationStyle.Camelot));
    }

    // What each notation writes for A minor and A-flat major, in every place a key is named. The wheel notations
    // add a code to the name; Musical is the name, and repeating it as a "code" would only say it twice.
    [Theory]
    [InlineData(KeyNotationStyle.Camelot, "A minor · 8A · 128 BPM", "A minor (8A), 127.6 BPM", "Mixes with 9A  7A  8B")]
    [InlineData(KeyNotationStyle.OpenKey, "A minor · 1m · 128 BPM", "A minor (1m), 127.6 BPM", "Mixes with 2m  12m  1d")]
    [InlineData(KeyNotationStyle.Musical, "A minor · 128 BPM", "A minor, 127.6 BPM", "Mixes with Em  Dm  C")]
    public void EveryPlaceAKeyIsNamed_FollowsTheNotation(KeyNotationStyle notation, string summary, string clipboard, string mixes)
    {
        Assert.Equal(summary, DisplayText.Summary(Key(AMinor), Tempo(128), notation));
        Assert.Equal(clipboard, DisplayText.ForClipboard(Key(AMinor), Tempo(127.6), notation));
        Assert.Equal(mixes, DisplayText.MixesWith(AMinor, notation));
        Assert.Equal(summary, DisplayText.Tooltip(Reading(ListeningState.Listening, Key(AMinor), Tempo(128)), Capturing, paused: false,
            KeyDetectionMode.Full, notation));
    }

    [Theory]
    [InlineData(KeyNotationStyle.Camelot, "A♭ major (4B)")]
    [InlineData(KeyNotationStyle.OpenKey, "A♭ major (9d)")]
    [InlineData(KeyNotationStyle.Musical, "A♭ major")]
    public void ANameWithItsCode_IsNotRepeatedInMusicalNotation(KeyNotationStyle notation, string expected)
    {
        Assert.Equal(expected, DisplayText.NameWithCode(AFlatMajor, notation));
    }

    [Fact]
    public void TheClipboardText_IsPlainAscii_InEveryNotation()
    {
        foreach (KeyNotationStyle notation in Enum.GetValues<KeyNotationStyle>())
        {
            foreach (MusicalKey key in MusicalKey.All())
            {
                Assert.All(DisplayText.ForClipboard(Key(key), Tempo(120), notation), c => Assert.True(c < 128, $"{notation} {key.Name}: {c}"));
            }
        }
    }

    [Fact]
    public void Tooltip_SaysPaused_WhenPaused()
    {
        Assert.Equal("TrayKey - paused", DisplayText.Tooltip(null, Capturing, paused: true, KeyDetectionMode.Full, KeyNotationStyle.Camelot));
    }

    [Fact]
    public void Tooltip_PutsACaptureProblemFirst()
    {
        var broken = new CaptureStatus(false, null, CaptureProblem.NoUsableDevice);

        Assert.Equal("TrayKey - No usable output device.", DisplayText.Tooltip(null, broken, paused: false, KeyDetectionMode.Full,
            KeyNotationStyle.Camelot));
    }

    [Theory]
    [InlineData(ListeningState.Idle, "TrayKey - nothing playing")]
    [InlineData(ListeningState.Buffering, "TrayKey - listening…")]
    public void Tooltip_NamesTheStateWhenThereIsNoKeyYet(ListeningState state, string expected)
    {
        Assert.Equal(expected, DisplayText.Tooltip(Reading(state), Capturing, paused: false, KeyDetectionMode.Full, KeyNotationStyle.Camelot));
    }

    [Fact]
    public void Tooltip_NamesAPlayerThatPlaysUnheard_InsteadOfNothingPlaying()
    {
        var spotify = new NowPlaying("Strobe", "deadmau5", "Spotify.exe");
        var unknown = new NowPlaying("Strobe", "deadmau5", "0123456789ABCDEF");

        Assert.Equal("TrayKey - can't hear Spotify", DisplayText.Tooltip(Reading(ListeningState.Idle), Capturing, paused: false,
            KeyDetectionMode.Full, KeyNotationStyle.Camelot, unheard: spotify));
        Assert.Equal("TrayKey - can't hear the player", DisplayText.Tooltip(null, Capturing, paused: false, KeyDetectionMode.Full,
            KeyNotationStyle.Camelot, unheard: unknown));

        // Sound is being analysed, or the app is paused: then the report is not the news.
        Assert.Equal("TrayKey - listening…", DisplayText.Tooltip(Reading(ListeningState.Buffering), Capturing, paused: false,
            KeyDetectionMode.Full, KeyNotationStyle.Camelot, unheard: spotify));
        Assert.Equal("TrayKey - paused", DisplayText.Tooltip(null, Capturing, paused: true, KeyDetectionMode.Full, KeyNotationStyle.Camelot,
            unheard: spotify));
    }

    [Fact]
    public void Tooltip_ShowsTheSummary_OnceThereIsAReading()
    {
        ListeningReading reading = Reading(ListeningState.Listening, Key(AMinor), Tempo(128));

        Assert.Equal("A minor · 8A · 128 BPM", DisplayText.Tooltip(reading, Capturing, paused: false, KeyDetectionMode.Full,
            KeyNotationStyle.Camelot));
    }

    [Fact]
    public void Tooltip_ShowsTheHeldKey_DuringARestInATrackThatIsPlaying_NotNothingPlaying()
    {
        ListeningReading rest = Reading(ListeningState.Quiet, Key(AMinor), Tempo(128));

        Assert.Equal("A minor · 8A · 128 BPM", DisplayText.Tooltip(rest, Capturing, paused: false, KeyDetectionMode.Full, KeyNotationStyle.Camelot));
    }

    [Fact]
    public void Tooltip_NeverPassesOffTheFallbackAsTheRealModel()
    {
        ListeningReading reading = Reading(ListeningState.Listening, Key(AMinor), Tempo(128));

        Assert.EndsWith(" (basic key detection)", DisplayText.Tooltip(reading, Capturing, paused: false, KeyDetectionMode.Basic,
            KeyNotationStyle.Camelot));
        Assert.EndsWith(" (key model missing)", DisplayText.Tooltip(reading, Capturing, paused: false, KeyDetectionMode.Unavailable,
            KeyNotationStyle.Camelot));
        Assert.DoesNotContain("basic", DisplayText.Tooltip(reading, Capturing, paused: false, KeyDetectionMode.Full, KeyNotationStyle.Camelot));
    }

    [Fact]
    public void Tooltip_FitsWindowsLimitOf127Characters()
    {
        Assert.Equal(127, DisplayText.FitTooltip(new string('x', 300)).Length);
        Assert.Equal("short", DisplayText.FitTooltip("short"));
        Assert.Equal(127, DisplayText.FitTooltip(new string('x', 127)).Length);
    }

    [Fact]
    public void ACaptureProblem_IsPutInWords_AndNoProblemIsNull()
    {
        Assert.Null(DisplayText.ProblemText(CaptureProblem.None));
        Assert.Equal("The audio device stopped.", DisplayText.ProblemText(CaptureProblem.DeviceStopped));
        Assert.Equal("No usable output device.", DisplayText.ProblemText(CaptureProblem.NoUsableDevice));
        Assert.Equal("Could not start listening.", DisplayText.ProblemText(CaptureProblem.CouldNotStart));
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayText.ProblemText((CaptureProblem)99));
    }

    [Theory]
    [InlineData(CaptureProblem.MicrophoneBlocked, "Windows is not letting the app use the microphone.")]
    [InlineData(CaptureProblem.NoMicrophone, "No microphone found.")]
    [InlineData(CaptureProblem.MicrophoneUnavailable, "The microphone could not be opened.")]
    [InlineData(CaptureProblem.MicrophoneSilent, "The microphone is silent.")]
    public void EachOfTheMicrophonesProblems_HasItsOwnSentence(CaptureProblem problem, string sentence)
    {
        Assert.Equal(sentence, DisplayText.ProblemText(problem));
    }

    [Fact]
    public void OnTheMicrophone_TheTooltipSaysSo_AndOnThisPcItDoesNot()
    {
        var capture = new CaptureStatus(true, "Microphone Array", CaptureProblem.None, Source: AudioSource.Microphone);

        string pc = DisplayText.Tooltip(null, capture, paused: false, KeyDetectionMode.Full, KeyNotationStyle.Musical);
        string microphone = DisplayText.Tooltip(null, capture, paused: false, KeyDetectionMode.Full, KeyNotationStyle.Musical,
            source: AudioSource.Microphone);

        Assert.DoesNotContain("microphone", pc, StringComparison.OrdinalIgnoreCase);
        Assert.Equal($"{pc} (microphone)", microphone);
        Assert.EndsWith("(microphone)", microphone, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMicrophoneSuffix_GoesInsideTheKeyModelsNote_SoTheNoteStaysLast()
    {
        var capture = new CaptureStatus(true, "Microphone Array", CaptureProblem.None);

        string text = DisplayText.Tooltip(null, capture, paused: false, KeyDetectionMode.Basic, KeyNotationStyle.Musical,
            source: AudioSource.Microphone);

        Assert.EndsWith("(basic key detection)", text, StringComparison.Ordinal);
        Assert.Contains("(microphone)", text, StringComparison.Ordinal);
    }
}

public class TrackTextTests
{
    private static readonly MusicalKey AFlatMajor = new(8, KeyMode.Major);

    private static TrackEntry Entry(string title, string artist, MusicalKey? key = null, double? bpm = null, bool settled = true) =>
        new(new NowPlaying(title, artist, "Spotify"),
            key is { } k ? new KeyEstimate(k, 0.9, 0.95, settled, 15) : null,
            bpm is { } b ? new TempoEstimate(b, 0.9, settled, 15) : null);

    [Fact]
    public void NowPlaying_IsTheTitleAndTheArtist()
    {
        Assert.Equal("Song One — Artist A", DisplayText.TrackName(new NowPlaying("Song One", "Artist A", "Spotify")));
    }

    [Theory]
    [InlineData("Song One", "", "Song One")]
    [InlineData("", "Artist A", "Artist A")]
    [InlineData("", "", "Unknown track")]
    [InlineData("  Song One  ", "  ", "Song One")]
    public void NowPlaying_SaysWhatIsKnown_AndNeverShowsAnEmptyLine(string title, string artist, string expected)
    {
        Assert.Equal(expected, DisplayText.TrackName(new NowPlaying(title, artist, "Spotify")));
    }

    [Fact]
    public void ALongTitle_IsCutWithAnEllipsis_SoAMenuStaysNarrow()
    {
        string name = DisplayText.TrackName(new NowPlaying(new string('x', 200), "Artist", "Spotify"));

        Assert.Equal(DisplayText.MaximumTrackNameLength, name.Length);
        Assert.EndsWith("…", name);
    }

    [Fact]
    public void ARowOfTheList_HasTheNameOnTheLeft_AndWhatWasHeardOnTheRight()
    {
        TrackRow row = DisplayText.TrackRowOf(Entry("Song One", "Artist A", AFlatMajor, 128), KeyNotationStyle.Camelot);

        Assert.Equal("Song One — Artist A", row.Title);
        Assert.Equal("4B · 128 BPM", row.Detail);
    }

    [Theory]
    [InlineData(KeyNotationStyle.Camelot, "4B · 128 BPM")]
    [InlineData(KeyNotationStyle.OpenKey, "9d · 128 BPM")]
    [InlineData(KeyNotationStyle.Musical, "A♭ · 128 BPM")]
    public void ARowOfTheList_FollowsTheNotation(KeyNotationStyle notation, string expected)
    {
        Assert.Equal(expected, DisplayText.TrackDetail(Entry("Song One", "Artist A", AFlatMajor, 128), notation));
    }

    [Fact]
    public void ARowOfTheList_MarksWhatNeverSettled_AndSaysWhatIsKnown()
    {
        Assert.Equal("4B? · 128 BPM?", DisplayText.TrackDetail(Entry("Song One", "Artist A", AFlatMajor, 128, settled: false),
            KeyNotationStyle.Camelot));
        Assert.Equal("128 BPM", DisplayText.TrackDetail(Entry("Song One", "Artist A", null, 128), KeyNotationStyle.Camelot));
        Assert.Equal(string.Empty, DisplayText.TrackDetail(Entry("Song One", "Artist A"), KeyNotationStyle.Camelot));
    }

    [Fact]
    public void ARowOfTheList_IsReadAsOneLine_ByAScreenReader()
    {
        Assert.Equal("Song One — Artist A, 4B · 128 BPM", DisplayText.TrackRowOf(Entry("Song One", "Artist A", AFlatMajor, 128),
            KeyNotationStyle.Camelot).ToString());
        Assert.Equal("Song One — Artist A", DisplayText.TrackRowOf(Entry("Song One", "Artist A"), KeyNotationStyle.Camelot).ToString());
    }

    [Fact]
    public void ARecentTrack_ShowsItsKeyCodeAndTempo()
    {
        Assert.Equal("Song One — Artist A · A♭ major · 4B · 128 BPM", DisplayText.RecentTrack(Entry("Song One", "Artist A", AFlatMajor, 128),
            KeyNotationStyle.Camelot));
    }

    [Fact]
    public void ARecentTrackHeardOnlyPartly_ShowsWhatWasHeard()
    {
        Assert.Equal("Song One — Artist A · 128 BPM", DisplayText.RecentTrack(Entry("Song One", "Artist A", null, 128), KeyNotationStyle.Camelot));
        Assert.Equal("Song One — Artist A", DisplayText.RecentTrack(Entry("Song One", "Artist A"), KeyNotationStyle.Camelot));
    }

    [Fact]
    public void ARecentTrackNeverSettled_IsMarkedWithAQuestionMark()
    {
        Assert.Equal("Song One — Artist A · A♭ major? · 4B · 128 BPM?", DisplayText.RecentTrack(Entry("Song One", "Artist A", AFlatMajor, 128,
            settled: false), KeyNotationStyle.Camelot));
    }

    [Fact]
    public void WhatIsCopiedForATrack_IsPlainAscii_WithTheTitleFirst()
    {
        string text = DisplayText.TrackForClipboard(Entry("Song One", "Artist A", AFlatMajor, 127.6), KeyNotationStyle.Camelot);

        Assert.Equal("Song One - Artist A: Ab major (4B), 127.6 BPM", text);
    }

    [Fact]
    public void ACopiedTrackWithNothingHeard_IsJustTheName()
    {
        Assert.Equal("Song One - Artist A", DisplayText.TrackForClipboard(Entry("Song One", "Artist A"), KeyNotationStyle.Camelot));
    }
}
