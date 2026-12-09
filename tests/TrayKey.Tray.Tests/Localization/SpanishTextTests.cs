// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tray.Tests;

/// <summary>
/// The app in Spanish: a key's name is "Sol mayor" where the tile says "G", the sentences are neutral Spanish, and the clipboard
/// says it in plain words with BPM and its point unchanged. English stays exactly as it was (<see cref="DisplayTextTests"/>).
/// </summary>
[Collection(WindowsCollection.Name)]
public class SpanishTextTests
{
    private static readonly MusicalKey GMajor = new(7, KeyMode.Major);
    private static readonly MusicalKey EMinor = new(4, KeyMode.Minor);
    private static readonly MusicalKey BFlatMinor = new(10, KeyMode.Minor);

    private static KeyEstimate Key(MusicalKey key, bool settled = true) => new(key, 0.9, 0.95, settled, EvidenceSeconds: settled ? 15 : 3);

    private static TempoEstimate Tempo(double bpm, bool settled = true) => new(bpm, 0.9, settled, EvidenceSeconds: settled ? 15 : 3);

    private static ListeningReading Reading(ListeningState state, KeyEstimate? key = null, TempoEstimate? tempo = null) =>
        new(state, key, KeyRaw: null, tempo, TempoRaw: null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero,
            StartedNewSegment: false, TimeSpan.FromSeconds(2.5));

    private static readonly CaptureStatus Capturing = new(true, "Speakers", CaptureProblem.None);

    [Fact]
    public void AKeyIsNamedInSpanish_WhereItsTileStaysACode()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Sol mayor", DisplayText.KeyName(GMajor));
            Assert.Equal("Si♭ menor", DisplayText.KeyName(BFlatMinor));
            Assert.Equal("Sol mayor · 128 BPM", DisplayText.Summary(Key(GMajor), Tempo(128), KeyNotationStyle.Musical));
            Assert.Equal("Sol mayor · 9B · 128 BPM", DisplayText.Summary(Key(GMajor), Tempo(128), KeyNotationStyle.Camelot));
            Assert.Equal("Sol mayor? · 2d · 128 BPM?", DisplayText.Summary(Key(GMajor, settled: false), Tempo(128, settled: false),
                KeyNotationStyle.OpenKey));
            // the tile, the chips and the icon are codes, in every language
            Assert.Equal("G", DisplayText.Code(GMajor, KeyNotationStyle.Musical));
            Assert.Equal("9B", DisplayText.Code(GMajor, KeyNotationStyle.Camelot));
        }
    }

    [Fact]
    public void TheTooltip_SaysItInSpanish_InEveryState()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Sol mayor · 128 BPM", DisplayText.Tooltip(Reading(ListeningState.Listening, Key(GMajor), Tempo(128)), Capturing,
                paused: false, KeyDetectionMode.Full, KeyNotationStyle.Musical));
            Assert.Equal("TrayKey - en pausa", DisplayText.Tooltip(null, Capturing, paused: true, KeyDetectionMode.Full,
                KeyNotationStyle.Musical));
            Assert.Equal("TrayKey - no se reproduce nada", DisplayText.Tooltip(Reading(ListeningState.Idle), Capturing, paused: false,
                KeyDetectionMode.Full, KeyNotationStyle.Musical));
            Assert.Equal("TrayKey - escuchando…", DisplayText.Tooltip(Reading(ListeningState.Buffering), Capturing, paused: false,
                KeyDetectionMode.Full, KeyNotationStyle.Musical));
            Assert.Equal(
                "TrayKey - no se oye Spotify",
                DisplayText.Tooltip(null, Capturing, paused: false, KeyDetectionMode.Full, KeyNotationStyle.Musical, new NowPlaying("Strobe",
                    "deadmau5", "Spotify.exe")));
            Assert.Equal(
                "TrayKey - No hay ningún dispositivo de salida utilizable.",
                DisplayText.Tooltip(null, new CaptureStatus(false, null, CaptureProblem.NoUsableDevice), paused: false, KeyDetectionMode.Full,
                    KeyNotationStyle.Musical));
            Assert.EndsWith(" (detección básica de tonalidad)", DisplayText.Tooltip(Reading(ListeningState.Listening, Key(GMajor), Tempo(128)),
                Capturing, paused: false, KeyDetectionMode.Basic, KeyNotationStyle.Musical), StringComparison.Ordinal);
            Assert.EndsWith(" (falta el modelo de tonalidad)", DisplayText.Tooltip(Reading(ListeningState.Listening, Key(GMajor), Tempo(128)),
                Capturing, paused: false, KeyDetectionMode.Unavailable, KeyNotationStyle.Musical), StringComparison.Ordinal);
            Assert.True(DisplayText.Tooltip(null, Capturing, paused: true, KeyDetectionMode.Unavailable, KeyNotationStyle.Musical).Length <= 127);
        }
    }

    [Fact]
    public void TheCertainty_IsInSpanish_AndTheOtherKeyReadsInTheMiddleOfASentence()
    {
        var relative = new KeyEstimate(GMajor, 0.39, 0.52, IsSettled: true, EvidenceSeconds: 15);
        Assert.Equal(KeyCertainty.ProbablyRelative, KeyCertaintyScale.Fused.Of(relative));

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            // lower case, as the RAE writes a note's name in a sentence
            Assert.Equal("También podría ser mi menor", DisplayText.Certainty(relative, KeyDetectionMode.Full, KeyNotationStyle.Musical));
            Assert.Equal("También podría ser mi menor (9A)", DisplayText.Certainty(relative, KeyDetectionMode.Full, KeyNotationStyle.Camelot));
            Assert.Equal("Seguro", DisplayText.Certainty(new KeyEstimate(GMajor, 0.9, 0.95, true, 15), KeyDetectionMode.Full,
                KeyNotationStyle.Musical));
            Assert.Equal("Bastante seguro", DisplayText.Certainty(new KeyEstimate(GMajor, 0.5, 0.6, true, 15), KeyDetectionMode.Full,
                KeyNotationStyle.Musical));
            Assert.Equal("Dudoso", DisplayText.Certainty(new KeyEstimate(GMajor, 0.1, 0.2, true, 15), KeyDetectionMode.Full,
                KeyNotationStyle.Musical));
            Assert.Equal("Confirmando…", DisplayText.Certainty(new KeyEstimate(GMajor, 0.9, 0.95, false, 3), KeyDetectionMode.Full,
                KeyNotationStyle.Musical));
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal("Could also be E minor", DisplayText.Certainty(relative, KeyDetectionMode.Full, KeyNotationStyle.Musical));
        }
    }

    [Fact]
    public void TheClipboard_SaysTheKeyInPlainSpanishWords_WithBpmAndItsPointUnchanged()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Mi menor, 128.0 BPM", DisplayText.ForClipboard(Key(EMinor), Tempo(128), KeyNotationStyle.Musical));
            Assert.Equal("Si bemol menor, 127.6 BPM", DisplayText.ForClipboard(Key(BFlatMinor), Tempo(127.6), KeyNotationStyle.Musical));
            Assert.Equal("Si bemol menor (3A), 127.6 BPM", DisplayText.ForClipboard(Key(BFlatMinor), Tempo(127.6), KeyNotationStyle.Camelot));
            Assert.Equal("Sol mayor", DisplayText.ForClipboard(Key(GMajor), null, KeyNotationStyle.Musical));
            Assert.Equal("90.0 BPM", DisplayText.ForClipboard(null, Tempo(90), KeyNotationStyle.Musical));
            Assert.Equal(string.Empty, DisplayText.ForClipboard(null, null, KeyNotationStyle.Musical));

            var entry = new TrackEntry(new NowPlaying("Strobe", "deadmau5", "Spotify"), Key(EMinor), Tempo(128));
            Assert.Equal("Strobe - deadmau5: Mi menor, 128.0 BPM", DisplayText.TrackForClipboard(entry, KeyNotationStyle.Musical));
        }

        using (LanguageScope.Use(UiLanguage.English))
        {
            Assert.Equal("Bb minor (3A), 127.6 BPM", DisplayText.ForClipboard(Key(BFlatMinor), Tempo(127.6), KeyNotationStyle.Camelot));
        }
    }

    [Fact]
    public void AShortcut_IsShownWithSpanishKeyNames_AndStoredInEnglish()
    {
        var panel = new Hotkey(HotkeyModifiers.Windows | HotkeyModifiers.Shift, Keys.K);
        var delete = new Hotkey(HotkeyModifiers.Control, Keys.Delete);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Win+Mayús+K", HotkeyText.Display(panel));
            Assert.Equal("Ctrl+Supr", HotkeyText.Display(delete));
            Assert.Equal("Alt+Re Pág", HotkeyText.Display(new Hotkey(HotkeyModifiers.Alt, Keys.PageUp)));
            Assert.Equal("Win+Shift+K", panel.ToString());
            Assert.Equal("Guardado. Win+Mayús+K ahora muestra u oculta el panel desde cualquier aplicación.", SettingsHotkeyText.Saved(panel,
                HotkeyAction.TogglePanel));
            Assert.Equal("Quitado. Ya no hay ningún atajo para copiar la tonalidad y los BPM.",
                SettingsHotkeyText.Removed(HotkeyAction.CopyKeyAndBpm));
        }
    }

    [Fact]
    public void TheCaptureProblems_AreInSpanish()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("El dispositivo de audio se detuvo.", DisplayText.ProblemText(CaptureProblem.DeviceStopped));
            Assert.Equal("No se pudo empezar a escuchar.", DisplayText.ProblemText(CaptureProblem.CouldNotStart));
            Assert.Equal("Pista desconocida", DisplayText.TrackName(new NowPlaying(string.Empty, string.Empty, "Spotify")));
        }
    }

    [Fact]
    public void TheNotesRead_InSpanish_ForAScreenReader()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            Assert.Equal("Todavía no se oye ninguna nota.", NotesModel.Describe(null, null));
        }
    }

    [Fact]
    public void ThePanelsTitle_SaysSolMayor_AndItsTileStillSaysG_WithNarratorGivenTheWords()
    {
        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            using InfoPanel panel = OffScreen.Panel();
            panel.ShowState(new PanelState { Capture = Capturing, Reading = Reading(ListeningState.Listening, Key(GMajor), Tempo(128)) });
            panel.LayOutPending();

            KeyNameLabel title = TextWalk.Descendants(panel).OfType<KeyNameLabel>().Single();
            Assert.Equal("Sol mayor", title.Text);
            Assert.Equal("Sol mayor", title.AccessibleName);
            Assert.Contains(TextWalk.Of(panel), text => text.Text == "Código de tonalidad G");

            panel.ShowState(new PanelState { Capture = Capturing, Reading = Reading(ListeningState.Listening, Key(BFlatMinor), Tempo(128)) });
            panel.LayOutPending();

            Assert.Equal("Si♭ menor", title.Text);
            Assert.Equal("Si bemol menor", title.AccessibleName);      // Narrator is given the word, not left to say ♭
        }
    }
}
