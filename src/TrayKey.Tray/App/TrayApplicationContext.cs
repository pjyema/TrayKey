// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using TrayKey.Audio;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;
using TrayKey.Tray.Analysis;
using TrayKey.Tray.Animation;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;
using TrayKey.Tray.Onboarding;
using TrayKey.Tray.Preferences;
using TrayKey.Tray.Shell;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.App;

/// <summary>The app: a tray icon showing the Camelot code, a tooltip with key and BPM, a menu, and a panel with the detail. All pipeline work
/// happens in <see cref="ListenerHost"/> on background threads; everything here runs on the UI thread, and readings are marshalled onto it
/// through the panel.</summary>
internal sealed partial class TrayApplicationContext : ApplicationContext
{
    private const double WindowSeconds = 15.0;

    private readonly RollingFileLog log;
    private readonly IKeyDetector keyDetector;
    private readonly KeyDetectionMode keyMode;
    private readonly ListenerHost listener;
    private readonly SourceSwitch sourceSwitch;
    // how the key tile's pulse makes its follower: madmom's tracker if its file is there, the onsets alone if not
    private readonly Func<IBeatFollower> beatFollowers;
    private LivePulse? panelPulse;      // the panel's pulse while the light is wanted: made when it becomes wanted, dropped when it stops
    private LivePulse? welcomePulse;    // the welcome's, the same way: a pulse follows one view's frames, so each has its own
    private readonly TrayIconPresenter trayIcon;
    private readonly TrayIconPromoter iconPromoter;
    private readonly InfoPanel panel;
    private readonly TrayContextMenu menu;
    private TraySettings settings;

    private ListeningReading? lastReading;
    private PitchProfile? lastPitch;
    private CaptureStatus captureStatus = new(false, null, CaptureProblem.None);
    private NowPlaying? unheard;
    private bool paused;
    private readonly NotificationPolicy notifications = new();
    private readonly TrackHistory history = new();
    private readonly TempoDisplay tempoDisplay;
    private readonly HotkeyCoordinator hotkeys;
    private readonly IDisposable motionSubscription;
    private readonly PowerEvents power;
    private readonly ToastWindow toast = new();
    private SettingsWindow? settingsWindow;
    private readonly WelcomeHost welcome;
    private readonly AnalysisHost analysis;
    private readonly FileOpenWindow fileReceiver;

    public TrayApplicationContext(RollingFileLog log, string? fileToOpen = null, string? updateFolder = null)
    {
        this.log = log;
        ShellLauncher.Diagnostics = log;
        settings = LaunchRules.AtStart(SettingsStore.Default.Load());
        tempoDisplay = new TempoDisplay { Range = settings.BpmRange };

        panel = new InfoPanel();
        _ = panel.Handle;

        keyDetector = ChooseKeyDetector(out keyMode, out string modelProblem);
        var tempoDetector = new SpectralFluxTempoDetector(SKeyOnnxKeyDetector.ModelSampleRate);
        beatFollowers = BeatFollowerFactory();
        listener = new ListenerHost(
            keyDetector, tempoDetector, SKeyOnnxKeyDetector.ModelSampleRate, WindowSeconds, log,
            new ChromaProfiler(SKeyOnnxKeyDetector.ModelSampleRate),
            liveNotesProfiler: () => new ChromaProfiler(SKeyOnnxKeyDetector.ModelSampleRate));      // its own: a profiler is not thread-safe
        sourceSwitch = new SourceSwitch(listener, history, log);
        listener.ReadingAvailable += (_, reading) => OnUiThread(() => ShowReading(reading));
        listener.CaptureStatusChanged += (_, status) => OnUiThread(() => ShowCaptureStatus(status));
        listener.AnalysisFailed += (_, _) => OnUiThread(ShowAnalysisFailure);
        listener.TrackChanged += (_, track) => OnUiThread(() => ShowTrack(track));
        listener.UnheardPlayerChanged += (_, track) => OnUiThread(() => ShowUnheard(track));
        // straight to the views, not through ShowState, which lays out; each takes them only while it is moving
        listener.NotesHeard += (_, pitch) => OnUiThread(() => ShowLiveNotes(pitch));
        panel.TrackChosen += (_, entry) => CopyTrack(entry);
        panel.SettingsRequested += (_, _) => OpenSettingsFromPanel();
        panel.PinToggled += (_, on) => SetPinned(on);
        panel.MicrophoneToggled += (_, _) => _ = ToggleMicrophoneAsync();
        // let go somewhere: it stays there until unpinned
        panel.PlaceMoved += (_, place) => ApplySettings(current => current with { PinnedPlace = place });
        motionSubscription = WindowsTheme.Follow(panel, () =>
        {
            UpdateLiveNotes();
            UpdatePulse();
        });      // Windows' Animation effects can change while the panel is up

        RefreshStartupEntry();

        // The window that analyses a song whole keeps its own detectors, made for each analysis (a detector is not thread-safe).
        analysis = new AnalysisHost(new AnalysisBindings(
            () => settings, () => keyMode, () => CertaintyScale,
            () => AnalysisParts.Make(ChooseKeyDetector, beatFollowers, WindowSeconds, log.Record), log.Record)
        {
            // The file plays on the output the PC's sound goes to, whatever the person is listening to the live panel with.
            Change = ApplySettings,
            NewPlayer = () => new FilePlayback(log.Record),
            LightDelay = () => TimeSpan.FromMilliseconds(LightDelays.Effective(settings, AudioSource.ThisPc, captureStatus.Output)),
            Installed = ModelLocator.HasChordModelFiles,
        });

        analysis.PlayingChanged += OnPlayingChanged;
        panel.SongDropped += (_, path) => analysis.Open(path);
        fileReceiver = new FileOpenWindow(FileOpenWindow.Caption, analysis.Open, log.Record);

        updateChecker = LoadUpdateChecker(updateFolder);
        menu = new TrayContextMenu(
            WithUpdateItems(new TrayMenuActions(
                ShowPanel: () => panel.ShowNearTray(),
                TogglePinned: () => SetPinned(!panel.Pinned),
                CopyKeyAndBpm: CopyToClipboard,
                ChooseBpmRange: ChooseBpmRange,
                TogglePause: TogglePauseAsync,
                ToggleMicrophone: ToggleMicrophoneAsync,
                ListDevices: ListDevices,
                ChooseDevice: ChooseDevice,
                ToggleStartup: ToggleStartup,
                AnalyseSong: analysis.OpenWithPicker,
                OpenSettings: OpenSettings,
                OpenLogFolder: OpenLogFolder,
                CopyDiagnostics: CopyDiagnostics,
                Quit: QuitAsync)),
            keyModelMissing: keyMode != KeyDetectionMode.Full,
            settings,
            StartupRegistration.IsEnabled);
        LogMenuClicks();

        menu.AnalyserInstalled = analysis.IsInstalled;
        panel.AcceptsSongs = analysis.IsInstalled;
        trayIcon = new TrayIconPresenter(menu.Menu, TogglePanel);
        hotkeys = new HotkeyCoordinator(log, notifications, (title, text) => trayIcon.Balloon(6000, title, text, ToolTipIcon.Warning), OnHotkey);
        UpdateIcon();
        iconPromoter = StartIconPromotion();

        // No balloon at launch: a missing model is a state, not an event. The panel says it in its status line
        // and the menu opens with it, and the reason goes to the log.
        string language = $"{UiLanguage.Current.Tag} ({(settings.Language is null ? "following Windows" : "chosen")})";
        string detection = keyMode == KeyDetectionMode.Full ? keyDetector.Name : $"the basic fallback ({modelProblem})";
        log.Record("app", $"started; language is {language}; key detection is {detection}");
        // Made before the first reading can arrive: a reading, a setting and the panel's showing all reach the welcome through it.
        welcome = new WelcomeHost(new WelcomeBindings(
            () => new WelcomeFacts(keyMode == KeyDetectionMode.Full, hotkeys.Of(HotkeyAction.TogglePanel), hotkeys.Of(HotkeyAction.CopyKeyAndBpm),
                CertaintyScale, ChecksForUpdates: updateChecker is not null),
            () => settings,
            () => StartupRegistration.IsEnabled,
            () => HeardFrom(Displayed),
            ApplySettings,
            SetStartup,
            OpenSettings,
            () => LightDelays.Effective(settings, listener.Source, captureStatus.Output)));
        welcome.WantsMotionChanged += (_, _) =>
        {
            UpdateLiveNotes();
            UpdatePulse();
        };

        // The panel's showing reaches the welcome, and what its visibility drives. Subscribed once the welcome exists: nothing shows the
        // panel before.
        panel.VisibleChanged += (_, _) =>
        {
            LogPanelVisibility();
            if (panel.Visible)
            {
                // here, not in OnPanelVisibilityChanged: ApplySettings calls that too, and a panel that was open already did not just show
                welcome.NotePanelShown();
                if (captureStatus.Problem == CaptureProblem.MicrophoneBlocked)
                {
                    listener.RetryCapture();      // the person may have just allowed it, which a refusal does not notice by itself
                }
            }

            OnPanelVisibilityChanged();
        };

        power = new PowerEvents(
            resumed: () =>
            {
                if (!paused)
                {
                    listener.OnSystemResumed();
                }
            },
            displayChanged: () => OnUiThread(() =>
            {
                LogDisplayChange();
                UpdateIcon();
            }));
        _ = StartListeningAsync();

        hotkeys.Register(settings);
        ShowHotkeysInMenu();
        StartUpdateChecks();     // after the welcome, panel and hotkeys: an update's report reaches them through ApplySettings (StartupOrderTests)
        ShowAtLaunch();
        // After the first run's welcome, not instead of it, once the message loop runs.
        if (fileToOpen is not null) { OnUiThread(() => analysis.Open(fileToOpen)); }
    }

    /// <summary>The default key detector (<see cref="KeyDetectorFactory"/>), and without S-KEY the model-less chroma detector rather than no key at
    /// all. "Basic" is shown wherever the tray talks about the key, so this is never mistaken for S-KEY's answer: a component is never
    /// swapped silently.</summary>
    private static IKeyDetector ChooseKeyDetector(out KeyDetectionMode mode, out string modelProblem)
    {
        IKeyDetector detector = KeyDetectorFactory.CreateDefault(out string description, chromaFallback: true)!;
        bool basic = detector is ChromaTemplateKeyDetector;
        mode = basic ? KeyDetectionMode.Basic : KeyDetectionMode.Full;
        modelProblem = basic ? description : string.Empty;
        return detector;
    }

    /// <summary>What opens by itself (<see cref="LaunchRules"/>): on the first run the welcome, in a window of its own and not the panel; after
    /// that the panel only if the person asked for it. This runs after the hotkeys are registered, so the welcome names the shortcut
    /// Windows really holds. The panel opens at the tray's corner, as it does for the hotkey: nobody has clicked the icon, and the pointer
    /// just after a start with Windows has not been moved, so it still sits wherever Windows left it, often the middle of the screen.</summary>
    private void ShowAtLaunch() =>
        settings = LaunchRules.Show(settings, SettingsStore.Default.Save, welcome.Open, () => panel.ShowNearTray(TrayAnchor()));

    private async Task StartListeningAsync()
    {
        try
        {
            // The devices chosen in an earlier run, before anything is captured.
            await listener.ChooseDeviceAsync(AudioSource.ThisPc, settings.OutputDevice?.Id);
            await listener.ChooseDeviceAsync(AudioSource.Microphone, settings.InputDevice?.Id);
            await listener.StartAsync();
        }
        catch (Exception exception)
        {
            log.Record("app", "could not start listening", exception);
            OnUiThread(() => ShowCaptureStatus(new CaptureStatus(false, null, CaptureProblem.CouldNotStart)));
        }
    }

    private void RefreshStartupEntry()
    {
        try
        {
            if (StartupRegistration.RefreshPath())
            {
                log.Record("app", "the start-with-Windows entry named another folder; it now names this one");
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            log.Record("app", "could not check the start-with-Windows entry", exception);
        }
    }

    private void OnUiThread(Action action) => UiThread.Post(panel, action);

    private void ShowReading(ListeningReading reading)
    {
        if (reading.StartedNewSegment)
        {
            // A new segment is new audio: the notes heard before it are no longer what is playing.
            lastPitch = null;
        }

        if (reading.Pitch is { } pitch)
        {
            lastPitch = pitch;
        }

        lastReading = reading;
        history.Observe(reading);
        LogReading(reading);
        Refresh();
    }

    private void ShowTrack(NowPlaying? track)
    {
        history.TrackChanged(track);
        ShowNowPlayingItem();
        RebuildRecentTracks();
    }

    private void ShowNowPlayingItem()
    {
        menu.NowPlaying.Visible = history.Current is not null;
        menu.NowPlaying.Text = history.Current is { } current ? Words.Format(Strings.Menu_NowPlaying,
            DisplayText.TrackName(current.Track)) : string.Empty;
    }

    private void RebuildRecentTracks()
    {
        menu.Recent.DropDownItems.Clear();
        foreach (TrackEntry entry in history.Recent)
        {
            menu.Recent.DropDownItems.Add(TrayMenu.Roomy(new ToolStripMenuItem(DisplayText.RecentTrack(tempoDisplay.ShownTrack(entry),
                settings.Notation, settings.Accidentals), null, (_, _) => CopyTrack(entry))
            {
                ToolTipText = Strings.Menu_CopyTracksTooltip,
            }));
        }

        menu.Recent.Enabled = menu.Recent.DropDownItems.Count > 0;
    }

    private void ShowCaptureStatus(CaptureStatus status)
    {
        LogCaptureStatus(status);
        captureStatus = status;
        Refresh();
        welcome.SyncLightDelay();
        BalloonMicrophoneProblem(status);
    }

    /// <summary>A microphone the app cannot use is said where the person will see it: in the panel's notice if it is open, and, if it is not,
    /// in one balloon (once per cause, then after a growing back-off), since the person just asked for it and then looked away.</summary>
    private void BalloonMicrophoneProblem(CaptureStatus status)
    {
        if (status.Source != AudioSource.Microphone || panel.Visible || MicrophoneNotice(status.Problem) is not { } notice)
        {
            return;
        }

        if (notifications.ShouldNotify("microphone", DateTimeOffset.UtcNow))
        {
            trayIcon.Balloon(6000, notice.Title, notice.Lines[0], ToolTipIcon.Warning);
        }
    }


    private void ShowUnheard(NowPlaying? track)
    {
        unheard = track;
        Refresh();
    }

    private void ShowAnalysisFailure()
    {
        // Once per cause, then only after a growing back-off, however often it fails. The detail is in the log.
        if (!notifications.ShouldNotify("analysis", DateTimeOffset.UtcNow))
        {
            return;
        }

        trayIcon.Balloon(5000, Strings.Balloon_AnalysisFailingTitle, Strings.Balloon_AnalysisFailingText, ToolTipIcon.Error);
    }

    private void Refresh()
    {
        ListeningReading? shown = Displayed;
        trayIcon.Tooltip = DisplayText.Tooltip(shown, captureStatus, paused, keyMode, settings.Notation, unheard, listener.Source,
            settings.Accidentals);
        menu.Summary.Text = trayIcon.Tooltip;
        panel.ShowState(BuildPanelState(shown));
        UpdateIcon();
        if (welcome.IsOpen)
        {
            welcome.ShowHeard(HeardFrom(shown));
        }
    }

    /// <summary>The scale the certainty words are read on: the one the detector behind the readings was measured on.</summary>
    private KeyCertaintyScale CertaintyScale => keyDetector is FusedKeyDetector ? KeyCertaintyScale.Fused : KeyCertaintyScale.SKeyAlone;

    private PanelState BuildPanelState(ListeningReading? shown)
    {
        return new PanelState
        {
            Reading = shown,
            Capture = captureStatus,
            Paused = paused,
            HeldForPlayback = hold?.Held == true,
            Source = listener.Source,
            KeyMode = keyMode,
            CertaintyScale = CertaintyScale,
            Notation = settings.Notation,
            Accidentals = settings.Accidentals,
            ShowCertainty = settings.ShowCertainty,
            ShowNotes = settings.ShowNotes,
            Animate = settings.AnimatePanel && MotionPreference.WindowsAnimates(),
            LightFollows = settings.LightFollows,
            LightDelayMilliseconds = LightDelays.Effective(settings, listener.Source, captureStatus.Output),
            Pitch = lastPitch,
            NowPlaying = history.Current is { } current ? tempoDisplay.ShownTrack(current) : null,
            Recent = [.. history.Recent.Select(tempoDisplay.ShownTrack)],
            PlayerUnheard = unheard is not null && !paused,
            Notice = unheard is not null && !paused ? PanelNotices.Unheard(unheard, captureStatus.DeviceName)
                : listener.Source == AudioSource.Microphone && !paused && MicrophoneNotice(captureStatus.Problem) is { } microphoneNotice
                    ? microphoneNotice
                : keyMode == KeyDetectionMode.Full ? null
                : PanelNotices.ModelMissing,
        };
    }

    private void UpdateIcon() => trayIcon.Update(lastReading, paused, settings.Notation, settings.Accidentals);

    /// <summary>The last reading as it is shown: the tempo folded into the chosen range, the detection untouched.</summary>
    private ListeningReading? Displayed =>
        lastReading is { } reading ? reading with { Tempo = tempoDisplay.Shown(reading.Tempo) } : null;

    /// <summary>What the welcome shows of the music: the reading as shown, and nothing while listening is paused (the icon is grey then).</summary>
    private ListeningReading? HeardFrom(ListeningReading? shown) => paused ? null : shown;

    /// <summary>The live notes are followed only while someone can see them move: the panel on screen with its notes view showing, or the
    /// welcome on its first page (which asks only when it may move), and motion allowed both by the person and by Windows (a still panel shows
    /// the 15 s profile, so measuring more would be for nothing).</summary>
    internal static bool LiveNotesWanted(bool panelVisible, bool welcomeWantsMotion, TraySettings settings, bool windowsAnimates) =>
        ((panelVisible && settings.ShowNotes) || welcomeWantsMotion) && settings.AnimatePanel && windowsAnimates;

    private void UpdateLiveNotes() =>
        listener.FollowsNotesLive = LiveNotesWanted(panel.Visible, welcome.WantsMotion, settings, MotionPreference.WindowsAnimates());

    /// <summary>The notes the live loop hears go to the panel while it is on screen with its notes view showing, and to the welcome; each keeps
    /// them only while it moves.</summary>
    private void ShowLiveNotes(PitchProfile? pitch)
    {
        if (panel.Visible && settings.ShowNotes)
        {
            panel.ShowLiveNotes(pitch);
        }

        welcome.ShowLiveNotes(pitch);
    }

    /// <summary>
    /// The key tile's light follows the music only while someone can see it move: the panel on screen, the person's motion setting on,
    /// Windows' <i>Animation effects</i> on and the light not turned off. Otherwise the panel has no pulse and nothing reads the buffer for it.
    /// </summary>
    internal static bool PulseWanted(bool panelVisible, TraySettings settings, bool windowsAnimates) =>
        panelVisible && settings.AnimatePanel && windowsAnimates && settings.LightFollows != LightFollows.Off;

    /// <summary>Gives the panel, and the welcome, a pulse while one is wanted and takes it away when it is not: a new one each time, so that it
    /// starts from what the buffer holds then. Each view has its own, since a pulse follows the frames of one clock.</summary>
    private void UpdatePulse()
    {
        bool windowsAnimates = MotionPreference.WindowsAnimates();
        FollowPulse(ref panelPulse, PulseWanted(panel.Visible, settings, windowsAnimates), panel.UsePulse);
        FollowPulse(ref welcomePulse, PulseWanted(welcome.WantsMotion, settings, windowsAnimates), welcome.UsePulse);
    }

    private void FollowPulse(ref LivePulse? pulse, bool wanted, Action<LivePulse?> give)
    {
        if (wanted && pulse is null)
        {
            pulse = listener.OpenPulse(beatFollowers());
            give(pulse);
        }
        else if (!wanted && pulse is not null)
        {
            pulse = null;
            give(null);
        }
    }

    /// <summary>How the pulse makes its follower: madmom's online beat tracker when its file is there and readable, or, without it, one that finds
    /// the onsets and no beat, so that the light follows the energy and the peaks and says so in the log once. The model is read once,
    /// here; each follower has its own state.</summary>
    private Func<IBeatFollower> BeatFollowerFactory()
    {
        if (!ModelLocator.TryReadBeatModel(out string json, out string reason))
        {
            log.Record("app", $"no beat model: {reason}");
            return () => new OnsetFollower(SKeyOnnxKeyDetector.ModelSampleRate);
        }

        if (!BeatModel.TryParse(json, out BeatModel? model, out string unreadable))
        {
            log.Record("app", $"the beat model could not be read: {unreadable}");
            return () => new OnsetFollower(SKeyOnnxKeyDetector.ModelSampleRate);
        }

        return () => new MadmomBeatFollower(model);
    }

    private void OnPanelVisibilityChanged()
    {
        bool wanted = panel.Visible && settings.ShowNotes;
        listener.ProfilesPitch = wanted;
        UpdateLiveNotes();
        UpdatePulse();
        if (wanted)
        {
            listener.AnalyzeSoon();
        }
    }

    private void CopyTrack(TrackEntry entry)
    {
        if (SetClipboard(DisplayText.TrackForClipboard(tempoDisplay.ShownTrack(entry), settings.Notation, settings.Accidentals)))
        {
            Announce(Strings.Toast_Copied);
        }
    }

    /// <summary>Another program can hold the clipboard for a moment; that is not worth a crash, only a word.</summary>
    private bool SetClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (ExternalException exception)
        {
            log.Record("app", "the clipboard was not available", exception);
            Announce(Strings.Toast_ClipboardInUse);
            return false;
        }
    }

    private void ChooseBpmRange(BpmRange range) => ApplySettings(current => current with { BpmRange = range });

    /// <summary>Every change to a setting goes through here, from the menu or the settings window: it is saved, and everything that shows or
    /// depends on it is brought up to date. The change is a function of the latest settings, so two places changing two different settings
    /// never undo each other.</summary>
    private void ApplySettings(Func<TraySettings, TraySettings> change)
    {
        TraySettings before = settings;
        settings = change(settings);
        SettingsStore.Default.Save(settings);
        LogSettingsChange(before);

        if (settings.Language != before.Language)
        {
            ApplyLanguage();
        }

        RescheduleUpdates(before);
        tempoDisplay.Range = settings.BpmRange;
        menu.ShowRange(settings.BpmRange);
        menu.ShowDevices(settings.OutputDevice, settings.InputDevice);

        if (settings.BpmRange != before.BpmRange)
        {
            log.Record("app", $"BPM range set to {BpmRanges.Label(settings.BpmRange)}");
        }

        ShowHotkeysInMenu();
        OnPanelVisibilityChanged();      // the notes view may have been turned on or off
        RebuildRecentTracks();
        Refresh();
        settingsWindow?.SyncFrom(settings, StartupRegistration.IsEnabled);
        welcome.Sync();
        analysis.Sync();
    }

    /// <summary>The language changed (chosen, or back to following Windows): the app speaks it from now on and every window, the menu and the
    /// tooltip say everything again. The words are set after the event that changed it returns, since a drop-down must not be refilled
    /// while it is still raising its own change.</summary>
    private void ApplyLanguage()
    {
        UiLanguage language = UiLanguage.Resolve(settings.Language, WindowsLanguages.Read());
        UiLanguage.Apply(language);
        log.Record("app", $"language is now {language.Tag} ({(settings.Language is null ? "following Windows" : "chosen")})");
        UiThread.Post(panel, ApplyText);
    }

    /// <summary>Puts every word the app holds in the language it speaks now: the panel, the menu, Settings and the welcome, then the
    /// tooltip and the panel's readings.</summary>
    private void ApplyText()
    {
        panel.ApplyText();
        menu.ApplyText(paused);
        ShowNowPlayingItem();
        ShowHotkeysInMenu();
        RebuildRecentTracks();
        settingsWindow?.ApplyText();
        welcome.ApplyText();
        analysis.ApplyText();
        updateWindow?.ApplyText();
        Refresh();
    }

    private void ShowHotkeysInMenu() => menu.ShowHotkeys(hotkeys.Of);

    private void OnHotkey(HotkeyAction action)
    {
        log.Detail("ui", $"hotkey pressed: {action}");
        switch (action)
        {
            case HotkeyAction.TogglePanel when panel.Visible:      // pinned or not: "toggle" means toggle, and a pinned panel comes back pinned
                panel.Hide();
                break;
            case HotkeyAction.TogglePanel:
                panel.ShowNearTray(TrayAnchor());
                break;
            case HotkeyAction.CopyKeyAndBpm:
                CopyToClipboard();
                break;
        }
    }

    /// <summary>The gear on the panel: the flyout goes away as Windows' own does when its gear is pressed, and Settings opens. A pinned
    /// panel stays, since the person put it there to stay.</summary>
    private void OpenSettingsFromPanel()
    {
        if (!panel.Pinned)
        {
            panel.Hide();
        }

        OpenSettings();
    }

    private void OpenSettings()
    {
        if (settingsWindow is not null)
        {
            settingsWindow.Activate();
            return;
        }

        var window = new SettingsWindow(settings, StartupRegistration.IsEnabled, hotkeys.TryRegister, hotkeys.PanelHotkeyProblem,
            offersUpdates: updateChecker is not null, listDevices: ListDevices);
        log.Detail("ui", "the settings window was opened");
        window.Changed += (_, change) => ApplySettings(change);
        window.DeviceChosen += (_, choice) => ChooseDevice(choice.Source, choice.Device);
        window.StartWithWindowsChanged += (_, on) => SetStartup(on);
        window.WelcomeRequested += (_, _) => welcome.Open();
        window.UninstallRequested += (_, _) => _ = QuitAsync();
        window.FormClosed += (_, _) =>
        {
            log.Detail("ui", "the settings window was closed");
            settingsWindow = null;
            window.Dispose();
        };
        settingsWindow = window;
        window.Show();
        window.Activate();
    }

    private void TogglePanel()
    {
        if (panel.Visible)
        {
            panel.Hide();
        }
        else
        {
            panel.ShowNearTray();
        }
    }

    /// <summary>Keeps the panel on top, or stops: one state, whether it came from the pin on the panel or the menu. It is saved, the
    /// menu's check mark and the pin follow it, and turning it on shows a hidden panel.</summary>
    private void SetPinned(bool on)
    {
        panel.Pinned = on;
        menu.Pin.Checked = on;
        // unpinned, the place is forgotten
        ApplySettings(current => current with { PanelPinned = on, PinnedPlace = on ? current.PinnedPlace : null });
        if (on && !panel.Visible)
        {
            panel.ShowNearTray();
        }
    }

    private void ToggleStartup() => SetStartup(!StartupRegistration.IsEnabled);

    private void SetStartup(bool on)
    {
        try
        {
            StartupRegistration.Set(on);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            log.Record("app", "could not change the startup setting", exception);
            trayIcon.Balloon(5000, Strings.Balloon_StartupFailedTitle, Strings.Balloon_StartupFailedText, ToolTipIcon.Error);
        }

        // Windows' own answer is the truth: if it refused, the menu and the settings window say so.
        menu.Startup.Checked = StartupRegistration.IsEnabled;
        settingsWindow?.SyncFrom(settings, StartupRegistration.IsEnabled);
        welcome.Sync();
        analysis.Sync();
    }

    private void CopyToClipboard()
    {
        string text = DisplayText.ForClipboard(Displayed?.Key, Displayed?.Tempo, settings.Notation, settings.Accidentals);
        if (text.Length == 0)
        {
            Announce(Strings.Toast_NothingToCopy);
        }
        else if (SetClipboard(text))
        {
            Announce(Words.Format(Strings.Toast_CopiedText, text));
        }
    }

    /// <summary>Confirms something the person did where they will see it: in the panel's status line if it is open, otherwise in a brief
    /// toast by the tray (a hotkey would otherwise work in silence).</summary>
    private void Announce(string message, int lingerMilliseconds = 2200)
    {
        if (panel.Visible)
        {
            panel.Flash(message);
        }
        else
        {
            toast.ShowText(message, TrayAnchor(), lingerMilliseconds);
        }
    }

    private static Point TrayAnchor()
    {
        Screen screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        return PanelPlacement.TrayCorner(screen.Bounds, screen.WorkingArea);
    }

    /// <summary>The microphone switch, from the panel or the menu: listens through the microphone, or back to this PC's sound. Like the pause it
    /// disables what asked for it while it works, and it writes nothing to the settings: the app always starts on this PC.</summary>
    private async Task ToggleMicrophoneAsync()
    {
        menu.Microphone.Enabled = false;
        panel.MicrophoneEnabled = false;
        try
        {
            await sourceSwitch.ToggleAsync(() => unheard = null);
            ShowNowPlayingItem();
            RebuildRecentTracks();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log.Record("app", "could not change what is listened to", exception);
        }
        finally
        {
            menu.ShowMicrophone(listener.Source == AudioSource.Microphone);
            menu.Microphone.Enabled = true;
            panel.MicrophoneEnabled = true;
            Refresh();
        }
    }

    /// <summary>A device chosen in the tray menu, or Windows' default again (<c>null</c>): it is saved, and capture moves to it if it is the source
    /// listened to. The other source keeps its device for when it is listened to.</summary>
    private void ChooseDevice(AudioSource source, AudioDevice? device)
    {
        LogDeviceChosen(source, device);
        ApplySettings(current => source == AudioSource.Microphone ? current with { InputDevice = device } : current with { OutputDevice = device });
        _ = MoveCaptureToDeviceAsync(source, device);
    }

    private async Task MoveCaptureToDeviceAsync(AudioSource source, AudioDevice? device)
    {
        try
        {
            await listener.ChooseDeviceAsync(source, device?.Id);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log.Record("app", "could not change the device listened to", exception);
        }
    }

    private async Task QuitAsync()
    {
        CrashPolicy.Quitting = true;
        log.Record("app", "quit");
        power.Dispose();
        trayIcon.Hide();

        // Whatever stopping the listener throws, the icon is already gone: the process must go with it.
        try
        {
            await listener.DisposeAsync();
        }
        finally
        {
            ExitThread();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            power.Dispose();
            DisposeUpdates();
            motionSubscription.Dispose();
            hotkeys.Dispose();
            toast.Dispose();
            settingsWindow?.Dispose();
            welcome.Dispose();
            analysis.Dispose();
            hold?.Dispose();
            fileReceiver.Dispose();
            iconPromoter.Dispose();
            trayIcon.Dispose();
            menu.Dispose();
            panel.Dispose();
            keyDetector.Dispose();
        }

        base.Dispose(disposing);
    }
}
