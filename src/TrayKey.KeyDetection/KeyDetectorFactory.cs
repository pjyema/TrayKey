// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>Which key detector the tray and the console harness run when nobody asks for a particular one: TrayKey's own networks when this copy
/// carries them; else madmom's key network; and otherwise either none or the model-less chroma detector, as the caller wants. S-KEY is never
/// chosen: no release carries it, and what runs here must be what a release runs. The decision lives here so that the two cannot disagree.</summary>
public static class KeyDetectorFactory
{
    /// <summary>
    /// Creates the default key detector. <paramref name="description"/> is what was made (<c>TrayKey</c> or <c>madmom</c>) or why TrayKey's own
    /// networks could not be used; beside madmom's name it also says why TrayKey's file was refused, when it is there. Without either model,
    /// <paramref name="chromaFallback"/> makes the chroma detector (the tray shows its answers as <i>basic</i>) instead of nothing: a
    /// caller that scores keys must not be handed a lesser detector it did not ask for. <paramref name="wrap"/> puts something round each
    /// model (the console harness's readings cache). Returns
    /// <c>null</c> when no model can be used and no fallback was asked for.
    /// </summary>
    public static IKeyDetector? CreateDefault(out string description, bool chromaFallback, Func<IKeyDetector, IKeyDetector>? wrap = null) =>
        CreateDefault(ModelLocator.FindDirectory(), out description, chromaFallback, wrap);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    internal static IKeyDetector? CreateDefault(
        string? directory, out string description, bool chromaFallback, Func<IKeyDetector, IKeyDetector>? wrap = null)
    {
        IKeyDetector Wrapped(IKeyDetector model) => wrap is null ? model : wrap(model);

        if (ModelLocator.TryCreateTrayKeyDetector(directory, out string ownProblem) is { } own)
        {
            description = "TrayKey";
            return Wrapped(own);
        }

        if (ModelLocator.TryCreateMadmomDetector(directory, out _) is { } madmom)
        {
            // A copy without the file only listens with the other model; one whose file is refused is damaged, and whoever reads the log should
            // learn that.
            description = "madmom" + (ModelLocator.HasTrayKeyModelFile(directory) ? $" ({ownProblem})" : string.Empty);
            return Wrapped(madmom);
        }

        description = ownProblem;
        return chromaFallback ? new ChromaTemplateKeyDetector(TrayKeyOnnxKeyDetector.ModelSampleRate) : null;
    }
}
