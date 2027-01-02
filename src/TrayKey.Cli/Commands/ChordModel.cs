// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics.CodeAnalysis;
using TrayKey.ChordDetection;
using TrayKey.Core.Chords;
using TrayKey.KeyDetection;

namespace TrayKey.Cli.Commands;

/// <summary>The chord model a command reads with: TrayKey's own, as the app does, or madmom's with <c>--chord-model madmom</c>.</summary>
/// <param name="Name">What the listing calls it.</param>
/// <param name="Crf">Its CRF.</param>
/// <param name="Create">Makes a detector; each song gets one of its own, which the analysis disposes.</param>
internal sealed record ChordModel(string Name, ChordCrf Crf, Func<IChordDetector> Create)
{
    public static bool TryRead(CommandLineOptions options, [NotNullWhen(true)] out ChordModel? model, out string reason)
    {
        if (options.MadmomChords)
        {
            model = ModelLocator.TryReadMadmomChordModel(out MadmomChordModelData? madmom, out reason)
                ? new ChordModel("madmom 2016 chord CNN (ONNX)", madmom.Crf, () => new MadmomOnnxChordDetector(madmom))
                : null;
        }
        else
        {
            model = ModelLocator.TryReadChordModel(out ChordModelData? own, out reason)
                ? new ChordModel("TrayKey (ONNX)", own.Crf, () => new TrayKeyOnnxChordDetector(own))
                : null;
        }

        return model is not null;
    }
}
