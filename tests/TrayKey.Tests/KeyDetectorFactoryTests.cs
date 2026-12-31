// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>Which key detector the tray and the console harness run by default: one decision, in one place.</summary>
public class KeyDetectorFactoryTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("traykey-factory-");

    public void Dispose()
    {
        folder.Delete(recursive: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>A models directory without TrayKey's own networks: madmom's, and S-KEY's as a source checkout has it when it is fetched.</summary>
    private string WithoutItsOwnNetworks()
    {
        foreach (string file in new[]
                 {
                     ModelLocator.SKeyModelFileName, ModelLocator.SKeyLabelsFileName,
                     ModelLocator.MadmomModelFileName, ModelLocator.MadmomLabelsFileName,
                 })
        {
            string source = Path.Combine(ModelLocator.FindDirectory()!, file);
            if (File.Exists(source))
            {
                File.Copy(source, Path.Combine(folder.FullName, file));
            }
        }

        return folder.FullName;
    }

    private static bool HasMadmom()
    {
        using MadmomOnnxKeyDetector? madmom = ModelLocator.TryCreateMadmomDetector(out _);
        return madmom is not null;
    }

    private static bool HasTrayKey()
    {
        using TrayKeyOnnxKeyDetector? own = ModelLocator.TryCreateTrayKeyDetector(out _);
        return own is not null;
    }

    [Fact]
    public void WithItsOwnNetworks_TheAppListensWithThemAlone()
    {
        Assert.SkipUnless(HasTrayKey(), "TrayKey's own key model is not on this machine.");
        var wrapped = new List<IKeyDetector>();

        using IKeyDetector? detector = KeyDetectorFactory.CreateDefault(out string description, chromaFallback: false, wrap: model =>
        {
            wrapped.Add(model);
            return model;
        });

        Assert.IsType<TrayKeyOnnxKeyDetector>(detector);
        Assert.Equal("TrayKey", description);
        Assert.Same(detector, Assert.Single(wrapped));
    }

    [Fact]
    public void WithoutAKeyModel_ACallerWhoWantsNoFallback_GetsNoDetector_AndTheReason()
    {
        IKeyDetector? detector = KeyDetectorFactory.CreateDefault(folder.FullName, out string description, chromaFallback: false);

        Assert.Null(detector);
        Assert.Contains(ModelLocator.TrayKeyModelFileName, description, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAKeyModel_TheChromaDetectorIsTheFallback_WhenAsked()
    {
        using IKeyDetector? detector = KeyDetectorFactory.CreateDefault(folder.FullName, out string description, chromaFallback: true);

        Assert.IsType<ChromaTemplateKeyDetector>(detector);
        Assert.Contains(ModelLocator.TrayKeyModelFileName, description, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutItsOwnNetworks_TheAppListensWithMadmomsAlone_EvenBesideSKey()
    {
        Assert.SkipUnless(HasMadmom(), "madmom's key network is not on this machine.");
        var wrapped = new List<IKeyDetector>();

        using IKeyDetector? detector = KeyDetectorFactory.CreateDefault(WithoutItsOwnNetworks(), out string description, chromaFallback: true,
            wrap: model =>
            {
                wrapped.Add(model);
                return model;
            });

        Assert.IsType<MadmomOnnxKeyDetector>(detector);
        Assert.Equal("madmom", description);
        Assert.Same(detector, Assert.Single(wrapped));
    }

    [Fact]
    public void WhenItsOwnNetworksAreRefused_MadmomsRun_AndTheDescriptionSaysWhy()
    {
        Assert.SkipUnless(HasMadmom(), "madmom's key network is not on this machine.");
        string models = WithoutItsOwnNetworks();
        File.WriteAllText(Path.Combine(models, ModelLocator.TrayKeyModelFileName), "not the pinned file");

        using IKeyDetector? detector = KeyDetectorFactory.CreateDefault(models, out string description, chromaFallback: true);

        Assert.IsType<MadmomOnnxKeyDetector>(detector);
        Assert.StartsWith("madmom (", description, StringComparison.Ordinal);
        Assert.Contains("unexpected file", description, StringComparison.Ordinal);
    }
}
