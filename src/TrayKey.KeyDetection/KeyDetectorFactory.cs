// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.KeyDetection;

/// <summary>Which key detector the tray and the console harness run when nobody asks for a particular one: TrayKey's own networks when this copy
/// carries them; else S-KEY fused with madmom's key network when it carries both, S-KEY alone when it carries only that, and otherwise either
/// none or the model-less chroma detector, as the caller wants. The decision lives here so that the two cannot disagree.</summary>
public static class KeyDetectorFactory
{
    /// <summary>
    /// Creates the default key detector. <paramref name="description"/> is what was made (<c>TrayKey</c>, <c>S-KEY + madmom</c> or <c>S-KEY</c>)
    /// or why S-KEY could not be used. Without any of these models,
    /// <paramref name="chromaFallback"/> makes the chroma detector (the tray shows its answers as <i>basic</i>) instead of nothing: a
    /// caller that scores keys must not be handed a lesser detector it did not ask for. <paramref name="wrap"/> puts something round each
    /// model (the console harness's readings cache); the fusion then does not dispose them. Returns
    /// <c>null</c> when no model can be used and no fallback was asked for.
    /// </summary>
    public static IKeyDetector? CreateDefault(out string description, bool chromaFallback, Func<IKeyDetector, IKeyDetector>? wrap = null) =>
        CreateDefault(ModelLocator.FindDirectory(), out description, chromaFallback, wrap);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    internal static IKeyDetector? CreateDefault(
        string? directory, out string description, bool chromaFallback, Func<IKeyDetector, IKeyDetector>? wrap = null)
    {
        IKeyDetector Wrapped(IKeyDetector model) => wrap is null ? model : wrap(model);

        if (ModelLocator.TryCreateTrayKeyDetector(directory, out _) is { } own)
        {
            description = "TrayKey";
            return Wrapped(own);
        }

        if (ModelLocator.TryCreateSKeyDetector(directory, out string problem) is not { } skey)
        {
            description = problem;
            return chromaFallback ? new ChromaTemplateKeyDetector(SKeyOnnxKeyDetector.ModelSampleRate) : null;
        }

        if (ModelLocator.TryCreateMadmomDetector(directory, out _) is { } madmom)
        {
            description = "S-KEY + madmom";
            return FusedKeyDetector.Default(Wrapped(skey), Wrapped(madmom), ownsModels: wrap is null);
        }

        description = "S-KEY";
        return Wrapped(skey);
    }
}
