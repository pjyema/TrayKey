// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;
using TrayKey.KeyDetection;
using TrayKey.Tray.Analysis;

namespace TrayKey.Tray.App;

/// <summary>What the song window and the folder window are given: the settings as they are when asked, and detectors of their own.</summary>
internal sealed partial class TrayApplicationContext
{
    private AnalysisBindings MakeAnalysisBindings(RollingFileLog log) => new(
        () => settings, () => keyMode, () => KeyCertaintyScale.Fused,
        () => AnalysisParts.Make(ChooseKeyDetector, beatFollowers, WindowSeconds, log.Record), log.Record)
    {
        MakeKeyAndTempoParts = () => AnalysisParts.MakeKeyAndTempo(ChooseKeyDetector, WindowSeconds),
        // The file plays on the output the PC's sound goes to, whatever the person is listening to the live panel with.
        Change = ApplySettings,
        NewPlayer = () => new FilePlayback(log.Record),
        LightDelay = () => TimeSpan.FromMilliseconds(LightDelays.Effective(settings, AudioSource.ThisPc, captureStatus.Output)),
        Installed = ModelLocator.HasChordModelFiles,
    };
}
