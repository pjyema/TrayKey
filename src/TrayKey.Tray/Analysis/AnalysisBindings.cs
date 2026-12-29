// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Core.Playback;
using TrayKey.Core.Song;
using TrayKey.Tray.App;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Analysis;

/// <summary>What the analysis window needs from the app that shows it: the settings and the key detector's kind it speaks by, the detectors an
/// analysis runs (made each time, since a detector is not thread-safe and the live listening has its own), and the log.</summary>
internal sealed record AnalysisBindings(
    Func<TraySettings> Settings,
    Func<KeyDetectionMode> KeyMode,
    Func<KeyCertaintyScale?> CertaintyScale,
    Func<SongAnalyzerParts> MakeParts,
    Action<string, string> Log)
{
    private readonly Func<SongAnalyzerParts>? keyAndTempoParts;

    /// <summary>The detectors for the folder window, which wants only the key and BPM; the app's leave out the rest, so that no chord model is
    /// loaded for each file.</summary>
    public Func<SongAnalyzerParts> MakeKeyAndTempoParts
    {
        get => keyAndTempoParts ?? MakeParts;
        init => keyAndTempoParts = value;
    }

    /// <summary>Makes the player that plays the song in the window; a test gives a fake, so no sound device is used.</summary>
    public Func<IFilePlayback> NewPlayer { get; init; } = () => new FilePlayback();

    /// <summary>Changes a setting as a function of the latest settings (the app saves it); a test's does nothing.</summary>
    public Action<Func<TraySettings, TraySettings>> Change { get; init; } = _ => { };

    /// <summary>How long the tile's light is held back while a song plays: the delay the panel uses for this PC's sound on the output now, since
    /// the file plays on that output. None unless the app says otherwise.</summary>
    public Func<TimeSpan> LightDelay { get; init; } = () => TimeSpan.Zero;

    /// <summary>Whether this copy has the song analyser: setup can leave it out (the chord model files and the Open with entries), and then
    /// no way of choosing a song may start it. A test's copy has it.</summary>
    public Func<bool> Installed { get; init; } = () => true;

    /// <summary>Tells the person the analyser is not in this copy, for a song that came by a way the menu's disabled item does not cover: a
    /// drop, a file given on the command line or one sent by a second copy.</summary>
    public Action NotInstalledNotice { get; init; } = () =>
        MessageBox.Show(Strings.Analysis_NotInstalled, DisplayText.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
}
