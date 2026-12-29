// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Imaging;
using TrayKey.Audio;
using TrayKey.Core.Chords;
using TrayKey.Core.Song;
using TrayKey.Tray.Analysis;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Onboarding;
using TrayKey.Tray.Preferences;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Styling;
using TrayKey.Tray.Widgets;

namespace TrayKey.Tray.Tools;

/// <summary>Shows the panel and the tray menu in each state on the real screen and saves what the screen shows, as PNGs: how a change to the look
/// is seen rather than assumed. The panel is captured from the screen, not painted to a bitmap, because the rounded corners, shadow and
/// border are the desktop window manager's and only exist on screen. Each state sits on a plain backdrop window so a shot does not depend
/// on the wallpaper; windows flash up for about a second per state.</summary>
internal static partial class SnapshotRunner
{
    private const int Margin = 48;
    private const int DefaultStageWidth = 1300;

    private static readonly KeyEstimate Settled = new(Key("A minor"), 0.86, 0.94, IsSettled: true, EvidenceSeconds: 15);
    private static readonly KeyEstimate Provisional = new(Key("F# minor"), 0.42, 0.55, IsSettled: false, EvidenceSeconds: 4);
    private static readonly KeyEstimate Flat = new(Key("Eb major"), 0.81, 0.9, IsSettled: true, EvidenceSeconds: 15);

    // B♭ minor: its name, its tile and its mixing keys (E♭m, Fm, D♭) are the flat-and-minor case that looks worst.
    private static readonly KeyEstimate FlatMinor = new(Key("Bb minor"), 0.83, 0.92, IsSettled: true, EvidenceSeconds: 15);

    public static void Run(string folder, bool dark, bool highContrast = false, string? only = null)
    {
        Directory.CreateDirectory(folder);
        WindowsTheme.ForcedDark = dark;
        WindowsTheme.ForcedHighContrast = highContrast;
        string theme = highContrast ? "high-contrast" : dark ? "dark" : "light";
        if (only is not null)
        {
            SaveOnly(only, folder, dark, theme);
            return;
        }

        // StaysOpen, not Pinned: the panel stays up for the shot, and the pin is drawn at rest, as people see it.
        foreach ((string name, PanelState state) in States())
        {
            SavePanel(Path.Combine(folder, $"panel-{name}-{theme}.png"), dark, state, pinned: false);
        }

        SavePanel(Path.Combine(folder, $"panel-pinned-{theme}.png"), dark, Playing(), pinned: true);
        SavePanel(Path.Combine(folder, $"panel-pinned-pointer-{theme}.png"), dark, Playing(), pinned: true, pointerOnPin: true);
        SaveLiveNotesPanel(Path.Combine(folder, $"panel-notes-live-{theme}.png"), dark);

        SaveSettingsWindow(Path.Combine(folder, $"settings-{theme}.png"), dark, hotkeyProblem: false);
        SaveSettingsWindow(Path.Combine(folder, $"settings-hotkey-problem-{theme}.png"), dark, hotkeyProblem: true);
        SaveSettingsWindow(Path.Combine(folder, $"settings-hotkey-recording-{theme}.png"), dark, hotkeyProblem: false, hotkeyRecording: true);
        SaveSettingsWindow(Path.Combine(folder, $"settings-default-hotkey-taken-{theme}.png"), dark, hotkeyProblem: false,
            openingProblem: "Win+Shift+K is already used by another program. Choose another shortcut.");
        SaveSettingsWindow(Path.Combine(folder, $"settings-small-screen-{theme}.png"), dark, hotkeyProblem: false, workingAreaHeight: 720);
        SaveSettingsWindow(Path.Combine(folder, $"settings-scrolled-{theme}.png"), dark, hotkeyProblem: false, workingAreaHeight: 720,
            scrolled: true);
        SaveSettingsWindow(Path.Combine(folder, $"settings-sound-{theme}.png"), dark, hotkeyProblem: false, soundCard: true);

        SaveWelcomeWindows(folder, dark, theme);
        SaveAnalysisWindows(folder, dark, theme);
        SaveBatchWindows(folder, dark, theme);
        SavePanelDropCue(Path.Combine(folder, $"panel-drop-cue-{theme}.png"), dark);
        SaveUpdateWindows(folder, dark, theme);

        using (var toast = new ToastWindow())
        {
            Capture(Path.Combine(folder, $"toast-{theme}.png"), dark, show: origin =>
            {
                toast.ShowText("Copied A minor, 128.0 BPM", origin);
                toast.Location = origin;      // it placed itself at the real taskbar; the shot is taken on the stage
                return toast;
            });
        }

        SaveIconSheet(Path.Combine(folder, $"icons-{theme}.png"), dark);

        using TrayContextMenu sample = SampleMenu();
        Capture(Path.Combine(folder, $"menu-{theme}.png"), dark, show: origin =>
        {
            sample.Menu.Show(origin);
            return sample.Menu;
        });

        using TrayContextMenu microphoneMenu = SampleMenu(microphone: true);
        Capture(Path.Combine(folder, $"menu-microphone-{theme}.png"), dark, show: origin =>
        {
            microphoneMenu.Menu.Show(origin);
            return microphoneMenu.Menu;
        });

        // The output submenu with the choice plugged in, and with it away (the default stands in for it, and the line says so).
        var unplugged = new AudioDevice("out-4", "USB DAC (D10)");
        foreach ((string name, AudioDevice chosen) in new[] { ("devices", SampleOutputs[1]), ("devices-away", unplugged) })
        {
            using TrayContextMenu devices = SampleMenu(outputDevice: chosen);
            devices.RefreshDevices();
            Capture(Path.Combine(folder, $"menu-{name}-{theme}.png"), dark, show: origin => ShowWithSubmenu(devices, devices.OutputDevices, origin));
        }
    }

    private static void SavePanel(string path, bool dark, PanelState state, bool pinned, bool pointerOnPin = false)
    {
        using var panel = new InfoPanel { StaysOpen = true, Pinned = pinned };
        panel.ShowState(state);
        if (pointerOnPin)
        {
            // The real pointer is the person's: the pin is shown as if it were on it.
            Descendants(panel).OfType<PinButton>().Single().ShowAsPointedAt(hovered: true, pressed: false);
        }

        Capture(path, dark, show: origin =>
        {
            panel.Location = origin;
            panel.Show();
            return panel;
        });
    }

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    /// <summary>The panel with motion on and the live notes posed: the chord that sounds now (E major, with its G sharp) as the bars, while the 15
    /// s view is A minor music. The live notes are fed every 200 ms as the app feeds them, since a stream that stops is stale after a
    /// second, and the shot is taken with the bars at rest.</summary>
    private static void SaveLiveNotesPanel(string path, bool dark)
    {
        using var panel = new InfoPanel { StaysOpen = true };
        panel.ShowState(Playing() with { Animate = true });
        PitchProfile now = Profile(0.05, 0.05, 0.05, 0.05, 1.0, 0.05, 0.05, 0.05, 0.85, 0.3, 0.05, 0.7);
        Capture(path, dark, show: origin =>
        {
            panel.Location = origin;
            panel.Show();
            for (int i = 0; i < 6; i++)
            {
                Pump(200);
                panel.ShowLiveNotes(now);
            }

            return panel;
        });
    }

    private static readonly CaptureStatus Listening = new(true, "Speakers (Realtek Audio)", CaptureProblem.None);
    private static readonly TempoEstimate Tempo128 = new(128, 0.9, true, 15);

    internal static PanelState Playing() => new()
    {
        Capture = Listening,
        Reading = Reading(ListeningState.Listening, Settled, Tempo128),
        Pitch = AMinorNotes,
    };

    internal static PanelState Finding() => Playing() with { Reading = Reading(ListeningState.Listening, Provisional, Tempo128), Pitch = null };

    internal static PanelState Found() => Finding() with
    {
        Reading = Reading(ListeningState.Listening, Provisional with { IsSettled = true },
        Tempo128)
    };

    internal static IEnumerable<(string Name, PanelState State)> States()
    {
        CaptureStatus listening = Listening;
        TempoEstimate tempo = Tempo128;
        PanelState playing = Playing();

        var recent = new[]
        {
            Entry("Midnight City", "M83", "Bb minor", 105, settled: true),
            Entry("Innerbloom", "RUFUS DU SOL", "F# minor", 122, settled: true),
            Entry("Sunset Lover", "Petit Biscuit", "Ab major", 90, settled: true),
            Entry("A track with a very long title that runs out of room", "An artist with a long name too", "D major", 174, settled: false),
            Entry("Strobe", "deadmau5", "E minor", 128, settled: true),
            Entry("Opus", "Eric Prydz", "C minor", 126, settled: true),
        };
        TrackEntry nowPlaying = new(new NowPlaying("Around the World", "Daft Punk", "Spotify"), Settled, tempo);

        yield return ("idle", new PanelState { Capture = listening });
        yield return ("buffering", new PanelState { Capture = listening, Reading = Reading(ListeningState.Buffering, null, null) });
        yield return ("provisional", new PanelState
        {
            Capture = listening,
            Reading = Reading(ListeningState.Listening, Provisional, new TempoEstimate(127.6, 0.5, false, 4)),
        });
        yield return ("settled", playing);
        yield return ("settled-full", playing with { NowPlaying = nowPlaying, Recent = recent });
        yield return ("camelot", playing with { Notation = KeyNotationStyle.Camelot, NowPlaying = nowPlaying, Recent = recent[..3] });
        yield return ("musical-flat", playing with
        {
            Reading = Reading(ListeningState.Listening, FlatMinor, tempo),
            Pitch = null,
            NowPlaying = nowPlaying,
            Recent = recent[..3],
        });
        yield return ("flats", playing with
        {
            Accidentals = Accidentals.Flats,
            Reading = Reading(ListeningState.Listening, new KeyEstimate(Key("C# minor"), 0.83, 0.92, IsSettled: true, EvidenceSeconds: 15), tempo),
            Pitch = null,
            NowPlaying = nowPlaying,
            Recent = recent[..3],
        });
        yield return ("openkey", playing with { Notation = KeyNotationStyle.OpenKey });
        yield return ("no-notes", playing with { ShowNotes = false, ShowCertainty = false });
        yield return ("last-heard", new PanelState
        {
            Capture = listening,
            Reading = Reading(ListeningState.Idle, Flat, tempo),
            Pitch = AMinorNotes,
            Recent = recent,
        });
        yield return ("basic", playing with { KeyMode = KeyDetectionMode.Basic, Notice = PanelNotices.ModelMissing });
        yield return ("problem", new PanelState { Capture = new CaptureStatus(false, null, CaptureProblem.NoUsableDevice) });
        yield return ("cant-hear", new PanelState
        {
            Capture = listening,
            Reading = Reading(ListeningState.Idle, null, null),
            NowPlaying = nowPlaying with { Key = null, Tempo = null },
            PlayerUnheard = true,
            Notice = PanelNotices.Unheard(nowPlaying.Track, listening.DeviceName),
        });

        // The microphone: on with a reading, and the three problems that come with a notice. The links do nothing here.
        var microphone = new CaptureStatus(
            true, "Microphone Array (Realtek Audio)", CaptureProblem.None, "48 kHz stereo", AudioSource.Microphone, "raw");
        yield return ("microphone", playing with { Capture = microphone, Source = AudioSource.Microphone });
        yield return ("microphone-blocked", new PanelState
        {
            Capture = new CaptureStatus(false, null, CaptureProblem.MicrophoneBlocked, Source: AudioSource.Microphone),
            Source = AudioSource.Microphone,
            Notice = PanelNotices.MicrophoneBlocked(() => { }),
        });
        yield return ("microphone-none", new PanelState
        {
            Capture = new CaptureStatus(false, null, CaptureProblem.NoMicrophone, Source: AudioSource.Microphone),
            Source = AudioSource.Microphone,
            Notice = PanelNotices.NoMicrophone(() => { }),
        });
        yield return ("microphone-silent", new PanelState
        {
            Capture = microphone with { Problem = CaptureProblem.MicrophoneSilent },
            Reading = Reading(ListeningState.Idle, null, null),
            Source = AudioSource.Microphone,
            Notice = PanelNotices.MicrophoneSilent(() => { }),
        });
    }

    private static readonly PitchProfile AMinorNotes = Profile(0.55, 0.05, 0.5, 0.06, 0.95, 0.4, 0.05, 0.5, 0.28, 1.0, 0.06, 0.45);

    private static PitchProfile Profile(params double[] energies) =>
        PitchProfile.TryCreate(energies, out PitchProfile? profile) ? profile! : throw new InvalidOperationException("Not a profile.");

    private static TrackEntry Entry(string title, string artist, string key, double bpm, bool settled) =>
        new(new NowPlaying(title, artist, "Spotify"), new KeyEstimate(Key(key), 0.85, 0.9, settled, 15), new TempoEstimate(bpm, 0.9, settled, 15));

    /// <summary>The settings window as a person first sees it, with a hotkey set. <paramref name="hotkeyProblem"/> also shows what happens when
    /// Windows refuses one, <paramref name="hotkeyRecording"/> a box that is waiting for the keys, <paramref name="openingProblem"/> the
    /// window as it opens when Windows refused the panel's default hotkey, <paramref name="workingAreaHeight"/> a screen too short for it and
    /// <paramref name="scrolled"/> that screen's window scrolled to the end.</summary>
    private static void SaveSettingsWindow(string path, bool dark, bool hotkeyProblem, bool hotkeyRecording = false,
        string? openingProblem = null, int? workingAreaHeight = null, bool scrolled = false, bool offersUpdates = false, bool soundCard = false)
    {
        var settings = new TraySettings
        {
            Notation = KeyNotationStyle.Musical,
            BpmRange = BpmRange.From70To140,
            PanelHotkey = TraySettings.DefaultPanelHotkey,
            // A device of the sample lists chosen, so the picture shows a name in the box.
            InputDevice = new AudioDevice("in-1", "Microphone Array (Realtek(R) Audio)"),
        };

        using var window = new SettingsWindow(settings, startWithWindows: true, (_,
            _) => hotkeyProblem ? "Ctrl+Alt+J is already used by another program." : null, openingProblem,
            offersUpdates: offersUpdates, listDevices: SampleDevices)
        {
            StartPosition = FormStartPosition.Manual,
            TopMost = true,      // above the backdrop, as the pinned panel is
        };

        Capture(path, dark, show: origin =>
        {
            if (workingAreaHeight is { } height)
            {
                // A 1366 by 768 screen gives 720: the window is as tall as that and scrolls. The pretend screen starts where the window does,
                // since showing a window fits it to the working area it is in.
                window.WorkingArea = new Rectangle(origin, new Size(1366, height));
                window.FitToContent();
            }

            window.Location = origin;
            window.Show();
            if (hotkeyProblem)
            {
                // The Clear button asks Windows about "no hotkey" like any change: this window's answer is a refusal, so the
                // message shows. It has to be pressed once the window is up: a button that is not shown cannot be clicked.
                // The last of the two Clear buttons is the copy shortcut's, whatever language its name is in.
                Button clear = AllControls(window).OfType<Button>().Last(button => button.Text == Strings.Settings_Clear);
                clear.PerformClick();
            }

            if (hotkeyRecording)
            {
                // The box has focus in real use; this app is not the active one while it is photographed, and an inactive
                // window gives no focus, so the box is told what focus would tell it.
                AllControls(window).OfType<HotkeyBox>().First().StartRecording();
            }

            if (scrolled || hotkeyProblem || hotkeyRecording || openingProblem is not null)
            {
                window.ScrollToEnd();       // the shortcuts' message, which the states about a shortcut are about, is near the end
            }

            if (soundCard)
            {
                window.Viewport.Offset = AllControls(window).OfType<Label>().First(label => label.Text == Strings.Settings_SectionSound).Top;
            }

            Pump(200);
            return window;
        });
    }

    /// <summary>The welcome's four pages, and the states a page has: page 1 while music plays (with the live notes posed), while the key is still
    /// being found, while the app listens for it and with the key model missing, page 3 with no panel shortcut held and with the "try it" line
    /// shown.</summary>
    private static void SaveWelcomeWindows(string folder, bool dark, string theme)
    {
        var held = new WelcomeFacts(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, CopyHotkey: null);
        for (int page = 0; page < WelcomeContent.PageCount; page++)
        {
            SaveWelcome(Path.Combine(folder, $"welcome-{page + 1}-{theme}.png"), dark, page, held);
        }

        SaveWelcome(Path.Combine(folder, $"welcome-1-playing-{theme}.png"), dark, page: 0, held, heard: Reading(ListeningState.Listening, Settled,
            Tempo128), liveNotes: AMinorNotes);
        SaveWelcome(Path.Combine(folder, $"welcome-1-provisional-{theme}.png"), dark, page: 0, held, heard: Reading(ListeningState.Listening,
            Provisional, new TempoEstimate(128, 0.5, IsSettled: false, 4)));
        SaveWelcome(Path.Combine(folder, $"welcome-1-listening-{theme}.png"), dark, page: 0, held, heard: Reading(ListeningState.Buffering, null,
            null));
        SaveWelcome(Path.Combine(folder, $"welcome-1-no-key-model-{theme}.png"), dark, page: 0, held with { KeyModelPresent = false });
        SaveWelcome(Path.Combine(folder, $"welcome-1-updates-{theme}.png"), dark, page: 0, held with { ChecksForUpdates = true });
        // The page at its tallest: both the note about the key model and the longer privacy line.
        SaveWelcome(Path.Combine(folder, $"welcome-1-updates-no-key-model-{theme}.png"), dark, page: 0,
            held with { ChecksForUpdates = true, KeyModelPresent = false });
        SaveWelcome(Path.Combine(folder, $"welcome-3-no-shortcut-{theme}.png"), dark, page: 2, new WelcomeFacts(KeyModelPresent: true,
            PanelHotkey: null, CopyHotkey: null));
        SaveWelcome(Path.Combine(folder, $"welcome-3-tried-{theme}.png"), dark, page: 2,
            held with { CopyHotkey = new Hotkey(HotkeyModifiers.Control | HotkeyModifiers.Alt, Keys.C) }, panelShown: true);
    }

    private static readonly int[] ChordRoots = [9, 5, 0, 7];

    /// <summary>A song as the analysis window shows it, made in code: no audio, no model. A key change, a tempo, a chord every few seconds and the
    /// notes of A minor; <paramref name="withChords"/> false is a copy without the chord model.</summary>
    internal static SongReport AnalysisReport(bool withChords = true, double duration = 274, bool beats = false)
    {
        double Duration = duration;
        double step = Duration / 40;
        ChordSegment[] chords = [.. Enumerable.Range(0, 40).Select(i => new ChordSegment(
            i * step, (i + 1) * step, new Chord(ChordRoots[i % 4], i % 4 == 0 ? ChordQuality.Minor : ChordQuality.Major),
            i is 1 or 3 or 20 ? 0.35 : 1))];       // chords 1, 3 and 20 are ones the app is unsure of: 1 and 3 are in the first view
        int buckets = (int)(Duration * Waveform.BucketsPerSecond);
        float[] top = [.. Enumerable.Range(0, buckets).Select(i =>
            0.15f + (0.7f * Math.Abs((float)Math.Sin(i / 900.0)) * (0.6f + (0.4f * (float)Math.Sin(i / 37.0)))))];
        return new SongReport(
            Duration,
            new KeyEstimate(Key("A minor"), 0.86, 0.94, IsSettled: true, EvidenceSeconds: 15),
            new TempoEstimate(128, 0.9, IsSettled: true, EvidenceSeconds: 15),
            [new KeySection(0, Duration * 161 / 274, Key("A minor")), new KeySection(Duration * 161 / 274, Duration, Key("C# minor"))],
            TempoCurve(Duration, i => 126 + (4 * Math.Sin(i / 2.0))),
            beats ? [.. Enumerable.Range(0, (int)(Duration * 2)).Select(i => i * 0.5)] : [],
            withChords ? chords : null,
            new Waveform([.. top.Select(v => -v)], top),
            new NotesTimeline([.. Enumerable.Repeat<PitchProfile?>(AMinorNotes, 60)]));
    }

    /// <summary>Readings every 5 s from 6 s, as the live path gave them, of the tempo <paramref name="bpmAt"/> says for each.</summary>
    private static TempoPoint[] TempoCurve(double duration, Func<double, double> bpmAt) =>
        [.. Enumerable.Range(0, (int)((duration - 6) / 5)).Select(i => new TempoPoint(6 + (5 * i), bpmAt(6 + (5 * i))))];

    private static AnalysisBindings AnalysisBindings() => new(
        () => new TraySettings(), () => KeyDetectionMode.Full, () => KeyCertaintyScale.Fused, () => throw new InvalidOperationException(),
        (_, _) => { });

    /// <summary>The analysis window in its four states: working, done, a file that cannot be read, and a copy with no chord model.</summary>
    private static void SaveAnalysisWindows(string folder, bool dark, string theme)
    {
        SaveAnalysis(Path.Combine(folder, $"analysis-analysing-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            Stages(window, finished: true, SongStage.Reading);
            Stages(window, finished: false, SongStage.KeyAndTempo, SongStage.Beats, SongStage.Chords, SongStage.Notes);
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-drop-cue-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowReport(AnalysisReport(beats: true));
            window.ShowDropCue(true);       // a song is dragged over the finished window
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-analysing-late-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            Stages(window, finished: true, SongStage.Reading, SongStage.KeyAndTempo, SongStage.Beats, SongStage.Notes);
            Stages(window, finished: false, SongStage.Chords);
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-done-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowReport(AnalysisReport(beats: true));
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-three-per-bar-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowReport(AnalysisReport(beats: true));
            window.SetBeatsPerBar(3);
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-long-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Long song.flac");
            window.ShowReport(AnalysisReport(duration: 360));
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-long-title-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Green Day - Wake Me Up When September Ends (Live at Wembley Stadium 2010 remastered).flac");
            window.ShowReport(AnalysisReport());
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-short-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Short song.flac");
            window.ShowReport(AnalysisReport(duration: 30));
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-playing-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowReport(AnalysisReport());
            window.ShowPlayingForPicture(70);
        });
        SaveSelectedChordPictures(folder, dark, theme);
        SaveAnalysis(Path.Combine(folder, $"analysis-error-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowProblem(AnalysisProblem.Unreadable);
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-tempo-change-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowReport(AnalysisReport() with { TempoCurve = TempoCurve(274, at => at < 120 ? 120 : 140) });
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-tempo-fast-{theme}.png"), dark, window =>
        {
            // A fast song: the lane's numbers on the right have the least room here (the axis is a few tens of BPM over a short plot).
            window.ShowAnalysing("Fast song.flac");
            window.ShowReport(AnalysisReport() with
            {
                Tempo = new TempoEstimate(183, 0.9, IsSettled: true, EvidenceSeconds: 15),
                TempoCurve = TempoCurve(274, i => 183 + Math.Sin(i / 2.0)),
            });
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-one-section-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowReport(AnalysisReport() with { KeySections = [new KeySection(0, 274, Key("C# minor"))] });
        });
        SaveAnalysis(Path.Combine(folder, $"analysis-no-chords-{theme}.png"), dark, window =>
        {
            window.ShowAnalysing("Strobe.flac");
            window.ShowReport(AnalysisReport(withChords: false));
        });
    }

    /// <summary>Tells a window that stages have started, and when <paramref name="finished"/> that they ended as well.</summary>
    private static void Stages(AnalysisWindow window, bool finished, params SongStage[] stages)
    {
        foreach (SongStage stage in stages)
        {
            window.ShowStage(new SongProgress(stage));
            if (finished)
            {
                window.ShowStage(new SongProgress(stage, Finished: true));
            }
        }
    }

    private static void SaveAnalysis(string path, bool dark, Action<AnalysisWindow> state)
    {
        using var window = new AnalysisWindow(AnalysisBindings(), windowsAnimation: () => false)
        {
            StartPosition = FormStartPosition.Manual,
            TopMost = true,      // above the backdrop, as the settings window is
        };
        state(window);

        // The window is 1100 logical pixels wide, which is wider than the stage the other windows are photographed on at a high scale.
        Capture(path, dark, show: origin =>
        {
            window.Location = origin;
            window.Show();
            Pump(200);
            return window;
        }, stageWidth: 2400);
    }

    private static void SaveWelcome(string path, bool dark, int page, WelcomeFacts facts, ListeningReading? heard = null, bool panelShown = false,
        PitchProfile? liveNotes = null)
    {
        using var window = new WelcomeWindow(facts, new TraySettings { PanelHotkey = facts.PanelHotkey }, startWithWindows: true,
            openTaskbarSettings: () => true)
        {
            StartPosition = FormStartPosition.Manual,
            TopMost = true,      // above the backdrop, as the settings window is
        };
        window.GoTo(page);
        window.ShowHeard(heard);
        if (panelShown)
        {
            window.NotePanelShown();
        }

        Capture(path, dark, show: origin =>
        {
            window.Location = origin;
            window.Show();
            Pump(200);

            // The live notes are fed every 200 ms as the app feeds them, and the shot is taken with the bars at rest.
            for (int fed = 0; liveNotes is not null && fed < 6; fed++)
            {
                window.ShowLiveNotes(liveNotes);
                Pump(200);
            }

            return window;
        });
    }

    private static IEnumerable<Control> AllControls(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control descendant in AllControls(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>Every key's tray icon in both notations at the sizes Windows asks for (16, 24, 32 px: 100, 150 and 200 % scale), on the taskbar's
    /// colour, blown up three times without smoothing so the pixels can be judged, and the idle note. Drawn straight from the badge
    /// renderer, so it needs no window.</summary>
    private static void SaveIconSheet(string path, bool dark)
    {
        KeyNotationStyle[] notations = [KeyNotationStyle.Musical, KeyNotationStyle.Camelot];
        int[] sizes = [16, 24, 32];
        const int Zoom = 3, Pad = 6, Columns = 12;
        Color taskbar = dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);

        // One block per notation and size: the twelve major keys in a row, the twelve minor keys under them.
        int blockHeight = 2 * ((sizes.Max() * Zoom) + Pad);
        int cellWidth = (sizes.Max() * Zoom) + Pad;
        using var sheet = new Bitmap((Columns * cellWidth) + Pad, (notations.Length * sizes.Length * blockHeight) + (Pad * 2) + (sizes.Max() * Zoom));
        using Graphics graphics = Graphics.FromImage(sheet);
        graphics.Clear(taskbar);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;

        int top = Pad;
        foreach (KeyNotationStyle notation in notations)
        {
            foreach (int size in sizes)
            {
                for (int index = 0; index < MusicalKey.Count; index++)
                {
                    MusicalKey key = MusicalKey.FromIndex(index);
                    using Bitmap icon = CamelotBadge.Render(KeyNames.Code(key, notation), CamelotBadge.ColourOf(key), size, faded: false);
                    graphics.DrawImage(icon, new Rectangle(Pad + ((index % Columns) * cellWidth), top + ((index / Columns) * (blockHeight / 2)),
                        size * Zoom, size * Zoom));
                }

                top += blockHeight;
            }
        }

        using Bitmap idle = CamelotBadge.Render(KeyGlyphs.Idle, CamelotBadge.IdleColour, sizes.Max(), faded: false);
        graphics.DrawImage(idle, new Rectangle(Pad, top, sizes.Max() * Zoom, sizes.Max() * Zoom));

        sheet.Save(path, ImageFormat.Png);
        Console.WriteLine(path);
    }

    private static readonly AudioDevice[] SampleOutputs =
    [
        new("out-1", "Speakers (Realtek(R) Audio)"),
        new("out-2", "Headphones (WH-1000XM5)"),
        new("out-3", "LG ULTRAGEAR (NVIDIA Audio)"),
    ];

    /// <summary>Opens the tray menu with one of its submenus beside it, as a person sees it (a submenu shown alone is sized without its owner's
    /// font and comes out too narrow). The two windows are one subject for the shot: the stand-in returned is never shown, and only has their
    /// union for its bounds.</summary>
    private static Panel ShowWithSubmenu(TrayContextMenu menu, ToolStripMenuItem submenu, Point origin)
    {
        menu.Menu.Close();
        menu.Menu.Show(origin);
        Pump(300);
        submenu.Select();
        submenu.ShowDropDown();
        Pump(300);
        return new Panel { Bounds = Rectangle.Union(menu.Menu.Bounds, submenu.DropDown.Bounds) };
    }

    private static AudioDevice[] SampleDevices(AudioSource source) =>
        source == AudioSource.Microphone ? [new("in-1", "Microphone Array (Realtek(R) Audio)"), new("in-2", "Headset (WH-1000XM5)")] : SampleOutputs;

    private static TrayContextMenu SampleMenu(bool microphone = false, AudioDevice? outputDevice = null, bool updates = false)
    {
        Action? update = updates ? () => { } : null;
        var nothing = new TrayMenuActions(() => { }, () => { }, () => { }, _ => { }, () => Task.CompletedTask, () => Task.CompletedTask,
            SampleDevices, (_, _) => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => Task.CompletedTask, update,
            update);
        var sample = new TrayContextMenu(nothing, keyModelMissing: false, new TraySettings { PanelPinned = true, OutputDevice = outputDevice },
            startsWithWindows: true);

        // Not auto-closing: this app is never the active one while it is being photographed, and a menu
        // closes itself the moment its app is not active.
        sample.Menu.AutoClose = false;
        sample.OutputDevices.DropDown.AutoClose = false;
        sample.ShowMicrophone(microphone);
        sample.Summary.Text = DisplayText.Summary(Settled, Tempo128, KeyNotationStyle.Musical);
        sample.NowPlaying.Visible = true;
        sample.NowPlaying.Text = Words.Format(Strings.Menu_NowPlaying, "Around the World — Daft Punk");
        sample.ShowPanel.ShortcutKeyDisplayString = HotkeyText.Display(TraySettings.DefaultPanelHotkey);
        sample.ShowPanel.ShowShortcutKeys = true;
        sample.Recent.Enabled = true;
        sample.Recent.DropDownItems.Add(TrayMenu.Roomy(new ToolStripMenuItem(DisplayText.RecentTrack(Entry("Midnight City", "M83", "Bb minor",
            105, settled: true), KeyNotationStyle.Musical))));
        return sample;
    }

    /// <summary>Shows something on a backdrop and saves it, with a margin for the shadow; <paramref name="show"/> shows it at the given point and
    /// returns it. Another window can end up over the backdrop while the machine is in use, so a shot whose corners are not the backdrop's
    /// colour is taken again; after the last try it is saved anyway, with a warning.</summary>
    private static void Capture(string path, bool dark, Func<Point, Control> show, int stageWidth = DefaultStageWidth)
    {
        const int Tries = 4;
        for (int attempt = 1; ; attempt++)
        {
            Color backdrop = BackdropColour(dark);
            using Bitmap shot = Stage(backdrop, show, stageWidth);
            bool clean = ShowsOnly(shot, backdrop) && ShowsSubject(shot, backdrop);
            if (clean || attempt == Tries)
            {
                if (!clean)
                {
                    Console.Error.WriteLine($"WARNING: {Path.GetFileName(path)} shows another window, or not the subject");
                }

                shot.Save(path, ImageFormat.Png);
                Console.WriteLine(path);
                return;
            }

            Pump(2000);
        }
    }

    /// <summary>The plain colour the tools put under what they photograph: a dark blue for the dark themes, a pale one for the light.</summary>
    internal static Color BackdropColour(bool dark) => dark ? Color.FromArgb(22, 28, 40) : Color.FromArgb(196, 214, 236);

    /// <summary>The stage the tools photograph and measure on: a borderless, top-most window in <paramref name="backdropColour"/> over the primary
    /// screen's working area, so what is put on it is not mixed up with the person's own windows. Not yet shown; the caller shows it and
    /// disposes it, and its <see cref="Control.Bounds"/> are the stage.</summary>
    internal static Form CreateStage(Color backdropColour, int width = DefaultStageWidth)
    {
        Rectangle work = Screen.PrimaryScreen!.WorkingArea;
        // Tall enough for the settings window at 200 % scale, which is about 1500 px with its shadow's margin.
        var stage = new Rectangle(work.Left + 16, work.Top + 16, Math.Min(work.Width - 32, width), Math.Min(work.Height - 32, 1800));
        return new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = stage,
            BackColor = backdropColour,
            ShowInTaskbar = false,
            TopMost = true,
        };
    }

    private static Bitmap Stage(Color backdropColour, Func<Point, Control> show, int stageWidth)
    {
        using Form backdrop = CreateStage(backdropColour, stageWidth);
        Rectangle stage = backdrop.Bounds;
        backdrop.Show();
        Pump(300);

        // Its size is read only once it has settled: a window scales itself to the monitor's DPI as it appears.
        Control shown = show(new Point(stage.Left + Margin, stage.Top + Margin));
        Pump(700);

        Bitmap shot = Grab(Rectangle.Intersect(Rectangle.Inflate(shown.Bounds, Margin, Margin), stage));
        shown.Hide();
        Pump(100);
        return shot;
    }

    /// <summary>Whether the margin round the subject is the backdrop's colour all the way round, sampled along all four edges and not only at the
    /// corners (a person's window that covers the middle of one side leaves the corners clean). The margin is there for the shadow, whose
    /// tail is a few levels off the backdrop at the corners and, in the light theme, up to about 26 at the middle of an edge.</summary>
    internal static bool ShowsOnly(Bitmap shot, Color backdrop)
    {
        const int Inset = 2;
        const int Step = 16;
        for (int x = Inset; x < shot.Width - Inset + Step; x += Step)
        {
            int at = Math.Min(x, shot.Width - 1 - Inset);
            if (!IsBackdrop(shot.GetPixel(at, Inset), backdrop) || !IsBackdrop(shot.GetPixel(at, shot.Height - 1 - Inset), backdrop))
            {
                return false;
            }
        }

        for (int y = Inset; y < shot.Height - Inset + Step; y += Step)
        {
            int at = Math.Min(y, shot.Height - 1 - Inset);
            if (!IsBackdrop(shot.GetPixel(Inset, at), backdrop) || !IsBackdrop(shot.GetPixel(shot.Width - 1 - Inset, at), backdrop))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsBackdrop(Color pixel, Color backdrop, int tolerance = 36) =>
        Math.Abs(pixel.R - backdrop.R) <= tolerance && Math.Abs(pixel.G - backdrop.G) <= tolerance && Math.Abs(pixel.B - backdrop.B) <= tolerance;

    private static bool ShowsSubject(Bitmap shot, Color backdrop)
    {
        Color centre = shot.GetPixel(shot.Width / 2, shot.Height / 2);
        return Math.Abs(centre.R - backdrop.R) > 16 || Math.Abs(centre.G - backdrop.G) > 16 || Math.Abs(centre.B - backdrop.B) > 16;
    }

    internal static Bitmap Grab(Rectangle region)
    {
        var shot = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(shot);
        try
        {
            graphics.CopyFromScreen(region.Location, Point.Empty, region.Size);
        }
        catch (Win32Exception exception) when (ScreenUnavailableException.IsCausedBy(exception))
        {
            shot.Dispose();
            throw new ScreenUnavailableException(ScreenUnavailableException.Explanation, exception);
        }

        return shot;
    }

    private static void Pump(int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    private static ListeningReading Reading(ListeningState state, KeyEstimate? key, TempoEstimate? tempo) =>
        new(state, key, KeyRaw: null, tempo, TempoRaw: null, WindowSeconds: 15, LevelDb: -20, TimeSpan.Zero, TimeSpan.Zero,
            StartedNewSegment: false, TimeSpan.FromSeconds(2.5));

    private static MusicalKey Key(string name) =>
        KeyNotation.TryParse(name, out MusicalKey key) ? key : throw new InvalidOperationException($"'{name}' is not a key.");
}
