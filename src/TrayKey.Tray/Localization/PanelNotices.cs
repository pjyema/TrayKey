// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.Tray.Flyout;

namespace TrayKey.Tray.Localization;

/// <summary>The panel's notices, written once: the app shows them and the snapshot tool photographs the same words.</summary>
internal static class PanelNotices
{
    /// <summary>What to say while the key model is missing: what it means and the way to put it back. The model is read at start, so the
    /// app has to be started again. Made at each use, so it is in the language the app speaks then.</summary>
    public static PanelNotice ModelMissing => new(Strings.Notice_ModelMissingTitle, [Strings.Notice_ModelMissingWhat, Strings.Notice_RestoreModel]);

    /// <summary>Windows does not let the app use the microphone: what to turn on, with a link to the page where it is turned on
    /// (<paramref name="openSettings"/>).</summary>
    public static PanelNotice MicrophoneBlocked(Action openSettings) => new(
        Strings.Notice_MicrophoneBlockedTitle, [Strings.Notice_MicrophoneBlockedBody],
        new NoticeLink(Strings.Notice_OpenMicrophoneSettings, openSettings));

    /// <summary>There is no microphone: plug one in or turn one on, with a link to the sound settings (<paramref name="openSettings"/>).</summary>
    public static PanelNotice NoMicrophone(Action openSettings) => new(
        Strings.Notice_NoMicrophoneTitle, [Strings.Notice_NoMicrophoneBody], new NoticeLink(Strings.Notice_OpenSoundSettings, openSettings));

    /// <summary>The microphone sends nothing at all: muted, or blocked without an error. The link goes to the sound settings
    /// (<paramref name="openSettings"/>).</summary>
    public static PanelNotice MicrophoneSilent(Action openSettings) => new(
        Strings.Notice_MicrophoneSilentTitle, [Strings.Notice_MicrophoneSilentBody], new NoticeLink(Strings.Notice_OpenSoundSettings, openSettings));

    /// <summary>The notice for a problem with the microphone, or <c>null</c> when it has none (the status line says it alone). The links open
    /// <paramref name="privacySettings"/> for a refusal and <paramref name="soundSettings"/> for the others.</summary>
    public static PanelNotice? ForMicrophone(CaptureProblem problem, Action privacySettings, Action soundSettings) => problem switch
    {
        CaptureProblem.MicrophoneBlocked => MicrophoneBlocked(privacySettings),
        CaptureProblem.NoMicrophone => NoMicrophone(soundSettings),
        CaptureProblem.MicrophoneSilent => MicrophoneSilent(soundSettings),
        _ => null,
    };

    /// <summary>A player says it is playing and nothing is heard: which player, where the app is listening, and the usual reasons, each
    /// with what to do (from loopback the three look the same, so all three are named).</summary>
    public static PanelNotice Unheard(NowPlaying track, string? device)
    {
        string? player = PlayerNames.Of(track.SourceApp);
        string output = string.IsNullOrWhiteSpace(device) ? Strings.Notice_DefaultOutput : device;
        return new PanelNotice(
            Words.Format(Strings.Notice_CantHearTitle, player ?? Strings.Player_Generic),
            [
                Words.Format(Strings.Notice_CantHearBody, player ?? Strings.Player_GenericCapitalised, output),
                Strings.Notice_CantHearAdvice,
            ]);
    }
}
