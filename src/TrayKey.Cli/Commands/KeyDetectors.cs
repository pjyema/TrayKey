// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Evaluation;
using TrayKey.KeyDetection;

namespace TrayKey.Cli.Commands;

/// <summary>The key detectors a run makes, and the readings caches around them (<c>--cache</c>): disposed together at the end, wrappers
/// first.</summary>
internal sealed class KeyDetectors(CommandLineOptions options) : IDisposable
{
    private readonly List<IDisposable> owned = [];
    private readonly List<CachingKeyDetector> caches = [];

    public IReadOnlyList<CachingKeyDetector> Caches => caches;

    public void Own(IDisposable model) => owned.Add(model);

    /// <summary>A model for a worker: with <c>--cache</c>, wrapped in a readings file of that worker's own. A fusion caches each of its
    /// models, so a sweep of its weights runs neither network again.</summary>
    public IKeyDetector Cached(IKeyDetector model, int worker)
    {
        owned.Add(model);
        if (options.CachePath is not { } directory)
        {
            return model;
        }

        var cached = new CachingKeyDetector(model, directory, worker);
        owned.Add(cached);
        caches.Add(cached);
        return cached;
    }

    /// <summary>The key detector <c>--key-detector</c> asks for, one per worker (they keep scratch buffers between calls), or <c>null</c>
    /// with why; all but the model-less chroma fallback need a downloaded model.</summary>
    public IKeyDetector? Create(int worker, out string why)
    {
        why = string.Empty;
        switch (options.KeyDetector)
        {
            case KeyDetectorChoice.Chroma:
                var chroma = new ChromaTemplateKeyDetector(KeyCommand.AnalysisSampleRate);
                owned.Add(chroma);
                return chroma;

            case KeyDetectorChoice.Madmom:
                return ModelLocator.TryCreateMadmomDetector(out why) is { } madmom ? Cached(madmom, worker) : null;

            case KeyDetectorChoice.Fused:
                if (ModelLocator.TryCreateSKeyDetector(out why) is not { } skeyPart)
                {
                    return null;
                }

                if (ModelLocator.TryCreateMadmomDetector(out why) is not { } madmomPart)
                {
                    skeyPart.Dispose();
                    return null;
                }

                return new FusedKeyDetector(
                    [(Cached(skeyPart, worker), options.FusionWeights[0]), (Cached(madmomPart, worker), options.FusionWeights[1])],
                    minorBias: options.FusionWeights[2],
                    ownsModels: false);

            case KeyDetectorChoice.SKey:
                return ModelLocator.TryCreateSKeyDetector(out why) is { } forced ? Cached(forced, worker) : null;

            default:
                // What the tray runs: the fusion when madmom is here, S-KEY alone when it is not; nothing, not the chroma detector, without S-KEY.
                IKeyDetector? chosen = KeyDetectorFactory.CreateDefault(out string description, chromaFallback: false, model => Cached(model,
                    worker));
                why = chosen is null ? description : string.Empty;
                return chosen;
        }
    }

    /// <summary>Says how many readings the caches answered and how many they computed.</summary>
    public void ReportCaches()
    {
        if (caches.Count > 0)
        {
            Console.WriteLine($"Readings    : {caches.Sum(c => c.Hits):N0} answered from the file, {caches.Sum(c => c.Misses):N0} computed and " +
                $"added");
        }
    }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--)
        {
            owned[i].Dispose();
        }
    }
}
