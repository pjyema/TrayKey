// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using TrayKey.Audio;
using TrayKey.Core.Chords;
using TrayKey.Tray.Flyout;

namespace TrayKey.Tray.Localization;

/// <summary>The words the tray shows, in one place so the icon, tooltip, menu and panel agree.</summary>
internal static class DisplayText
{
    /// <summary>The app's name, which is never translated. A <c>static readonly</c> field and not a <c>const</c>: the compiler would copy
    /// a constant into every place that shows it, and CA1303 would take each for a word never moved to the resources.</summary>
    public static readonly string AppName = "TrayKey";

    public const int MaximumTrackNameLength = 60;

    public static string TrackName(NowPlaying track)
    {
        string name = Compose(track, " — ");
        return name.Length <= MaximumTrackNameLength ? name : string.Concat(name.AsSpan(0, MaximumTrackNameLength - 1), "…");
    }

    public static string RecentTrack(TrackEntry entry, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic)
    {
        string heard = Summary(entry.Key, entry.Tempo, notation, accidentals);
        return heard.Length == 0 ? TrackName(entry.Track) : $"{TrackName(entry.Track)} · {heard}";
    }

    /// <summary>What was heard of a track, short enough to sit beside its name in a list: "8A · 128 BPM", or empty. The key's name is left
    /// to the spoken form, since a row has no room for both.</summary>
    public static string TrackDetail(TrackEntry entry, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic)
    {
        var parts = new List<string>(2);
        if (entry.Key is { } key)
        {
            parts.Add(Code(key.Key, notation, accidentals) + (key.IsSettled ? string.Empty : "?"));
        }

        if (entry.Tempo is { } tempo)
        {
            parts.Add(Bpm(tempo));
        }

        return string.Join(" · ", parts);
    }

    public static TrackRow TrackRowOf(TrackEntry entry, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic) =>
        new(entry, TrackName(entry.Track), TrackDetail(entry, notation, accidentals));

    public static string TrackForClipboard(TrackEntry entry, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic)
    {
        string heard = ForClipboard(entry.Key, entry.Tempo, notation, accidentals);
        string name = Compose(entry.Track, " - ");
        return heard.Length == 0 ? name : $"{name}: {heard}";
    }

    private static string Compose(NowPlaying track, string separator)
    {
        string title = track.Title.Trim();
        string artist = track.Artist.Trim();
        return (title.Length, artist.Length) switch
        {
            (0, 0) => Strings.Track_Unknown,
            (_, 0) => title,
            (0, _) => artist,
            _ => title + separator + artist,
        };
    }

    public static KeyName Name(MusicalKey key, Accidentals accidentals = Accidentals.Automatic) =>
        KeyNames.Name(key, UiLanguage.Current.NameLanguage, accidentals);

    /// <summary>A chord as a screen reader says it: "F sharp minor", "G seventh", "Re bemol con cuarta suspendida". The root is spelled as
    /// <paramref name="key"/> (the key section the chord starts in) spells its notes, as the chart name is: what is read is what is shown.</summary>
    public static string ChordSpoken(Chord chord, MusicalKey? key, Accidentals accidentals = Accidentals.Automatic)
    {
        string root = KeyNames.SpokenNote(key, chord.Root, UiLanguage.Current.NameLanguage, accidentals);
        return chord.Quality switch
        {
            ChordQuality.Major or ChordQuality.Minor => $"{root} {Name(new MusicalKey(chord.Root, chord.Mode)).Mode}",
            ChordQuality.Seventh => Words.Format(Strings.Analysis_ChordSpokenSeventh, root),
            ChordQuality.MajorSeventh => Words.Format(Strings.Analysis_ChordSpokenMajorSeventh, root),
            ChordQuality.MinorSeventh => Words.Format(Strings.Analysis_ChordSpokenMinorSeventh, root),
            ChordQuality.Sus2 => Words.Format(Strings.Analysis_ChordSpokenSus2, root),
            ChordQuality.Sus4 => Words.Format(Strings.Analysis_ChordSpokenSus4, root),
            ChordQuality.Diminished => Words.Format(Strings.Analysis_ChordSpokenDiminished, root),
            ChordQuality.Augmented => Words.Format(Strings.Analysis_ChordSpokenAugmented, root),
            _ => throw new ArgumentOutOfRangeException(nameof(chord), chord.Quality, "Unknown chord quality."),
        };
    }

    public static string KeyName(MusicalKey key, Accidentals accidentals = Accidentals.Automatic) => Name(key, accidentals).Display;

    /// <summary>The compact code a badge or chip shows for a key in the chosen notation: "8A", "1m", or "Am". Musical is the one notation
    /// that says what <see cref="KeyName"/> says, so callers that would repeat it use <see cref="NameWithCode"/>.</summary>
    public static string Code(MusicalKey key, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic) =>
        KeyNames.Code(key, notation, accidentals: accidentals);

    /// <summary>"A minor (8A)": the name and its code, or just the name when the notation has no code beyond it;
    /// <paramref name="inSentence"/> writes the name as it reads mid-sentence ("la menor (8A)").</summary>
    public static string NameWithCode(
        MusicalKey key, KeyNotationStyle notation, bool inSentence = false, Accidentals accidentals = Accidentals.Automatic)
    {
        string name = inSentence ? Name(key, accidentals).InSentence : KeyName(key, accidentals);
        return notation == KeyNotationStyle.Musical ? name : $"{name} ({Code(key, notation, accidentals)})";
    }

    /// <summary>"A minor · 8A · 124 BPM", or as much of it as is known. In Musical notation the code is left out: it would only repeat the
    /// name.</summary>
    public static string Summary(KeyEstimate? key, TempoEstimate? tempo, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic)
    {
        var parts = new List<string>(3);
        if (key is not null)
        {
            parts.Add(KeyName(key.Key, accidentals) + (key.IsSettled ? string.Empty : "?"));
            if (notation != KeyNotationStyle.Musical)
            {
                parts.Add(Code(key.Key, notation, accidentals));
            }
        }

        if (tempo is not null)
        {
            parts.Add(Bpm(tempo));
        }

        return string.Join(" · ", parts);
    }

    public static string Bpm(double bpm) => string.Create(CultureInfo.InvariantCulture, $"{bpm:F0} BPM");

    public static string Bpm(TempoEstimate tempo) =>
        string.Create(CultureInfo.InvariantCulture, $"{tempo.Bpm:F0} BPM{(tempo.IsSettled ? string.Empty : "?")}");

    /// <summary>What to put on the clipboard: plain text, settled or not, with the code in the chosen notation. The key's name is in the app's
    /// language in plain words ("Mi bemol menor") and English keeps ASCII ("Eb minor"); the code is ASCII ("Ebm"), and BPM keeps its point
    /// whatever the language.</summary>
    public static string ForClipboard(
        KeyEstimate? key, TempoEstimate? tempo, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic)
    {
        var parts = new List<string>(3);
        if (key is not null)
        {
            string name = Name(key.Key, accidentals).Plain;
            parts.Add(notation == KeyNotationStyle.Musical ? name : $"{name} ({KeyNames.Code(key.Key, notation, ascii: true, accidentals)})");
        }

        if (tempo is not null)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{tempo.Bpm:F1} BPM"));
        }

        return string.Join(", ", parts);
    }

    /// <summary>How sure we are, in words. Each grade means a measured hit rate on the scale of the detector that produced the key
    /// (<see cref="KeyCertaintyScale"/>), so "Confident" says the key is right about four times in five, not that it is certain. The basic
    /// key detector gets no grades: its confidence is not usable.</summary>
    public static string Certainty(KeyEstimate key, KeyDetectionMode keyMode, KeyNotationStyle notation, KeyCertaintyScale? scale = null,
        Accidentals accidentals = Accidentals.Automatic)
    {
        KeyCertainty certainty = (scale ?? KeyCertaintyScale.Fused).Of(key);
        if (certainty == KeyCertainty.Settling)
        {
            return Strings.Certainty_Settling;
        }

        if (keyMode != KeyDetectionMode.Full)
        {
            return string.Empty;
        }

        return certainty switch
        {
            KeyCertainty.Confident => Strings.Certainty_Confident,
            KeyCertainty.FairlySure => Strings.Certainty_FairlySure,
            KeyCertainty.ProbablyRelative => Words.Format(
                Strings.Certainty_CouldAlsoBe, NameWithCode(key.Key.Relative, notation, inSentence: true, accidentals)),
            _ => Strings.Certainty_Unsure,
        };
    }

    /// <summary>The keys that mix with <paramref name="key"/>, as a sentence: "Mixes with 9A  7A  8B". The panel draws them as chips; this
    /// is their text.</summary>
    public static string MixesWith(MusicalKey key, KeyNotationStyle notation, Accidentals accidentals = Accidentals.Automatic) =>
        Words.Format(Strings.Panel_MixesWithCodes, string.Join("  ", KeyComparison.MixableWith(key).Select(k => Code(k, notation, accidentals))));

    /// <summary>Tooltip text for the reading shown, if any, the capture, whether listening is paused, the key detector behind the reading,
    /// a player that plays unheard and, on the microphone, that it is the microphone.</summary>
    public static string Tooltip(
        ListeningReading? reading, CaptureStatus capture, bool paused, KeyDetectionMode keyMode, KeyNotationStyle notation,
        NowPlaying? unheard = null, AudioSource source = AudioSource.ThisPc, Accidentals accidentals = Accidentals.Automatic)
    {
        string text = paused ? Words.Format(Strings.Tooltip_Paused, AppName)
            : ProblemText(capture.Problem) is { } problem ? Words.Format(Strings.Tooltip_Problem, AppName, problem)
            : reading is null || reading.State == ListeningState.Idle
                ? unheard is null
                    ? Words.Format(Strings.Tooltip_NothingPlaying, AppName)
                    : Words.Format(Strings.Tooltip_CantHear, AppName, PlayerNames.Of(unheard.SourceApp) ?? Strings.Player_Generic)
            : reading.State == ListeningState.Buffering ? Words.Format(Strings.Tooltip_Listening, AppName)
            : Summary(reading.Key, reading.Tempo, notation, accidentals) is { Length: > 0 } summary ? summary
            : Words.Format(Strings.Tooltip_Listening, AppName);

        if (source == AudioSource.Microphone)
        {
            text = Words.Format(Strings.Tooltip_Microphone, text);
        }

        text = keyMode switch
        {
            KeyDetectionMode.Unavailable => Words.Format(Strings.Tooltip_KeyModelMissing, text),
            // Never mistaken for a key model's answer.
            KeyDetectionMode.Basic => Words.Format(Strings.Tooltip_BasicDetection, text),
            _ => text,
        };

        return FitTooltip(text);
    }

    public static string RangeLabel(BpmRange range) =>
        range == BpmRange.Auto ? Words.Format(Strings.BpmRange_Auto, BpmRanges.Numbers(range)) : BpmRanges.Numbers(range);

    /// <summary>Windows shows no more than 127 characters of a tooltip: what comes after is cut, whatever language it is in.</summary>
    public static string FitTooltip(string text) => text.Length <= 127 ? text : text[..127];

    /// <summary>The sentence for a capture problem, or <c>null</c> when there is none: Audio says which, the tray says it in the person's
    /// language.</summary>
    public static string? ProblemText(CaptureProblem problem) => problem switch
    {
        CaptureProblem.None => null,
        CaptureProblem.DeviceStopped => Strings.Problem_DeviceStopped,
        CaptureProblem.NoUsableDevice => Strings.Problem_NoUsableDevice,
        CaptureProblem.CouldNotStart => Strings.Problem_CouldNotStart,

        CaptureProblem.MicrophoneBlocked => Strings.Problem_MicrophoneBlocked,
        CaptureProblem.NoMicrophone => Strings.Problem_NoMicrophone,
        CaptureProblem.MicrophoneUnavailable => Strings.Problem_MicrophoneUnavailable,
        CaptureProblem.MicrophoneSilent => Strings.Problem_MicrophoneSilent,
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, "Unknown problem."),
    };
}
