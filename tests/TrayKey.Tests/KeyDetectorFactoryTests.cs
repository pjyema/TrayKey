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

    /// <summary>A models directory as a copy without TrayKey's own networks has it.</summary>
    private string WithoutItsOwnNetworks()
    {
        foreach (string file in new[]
                 {
                     ModelLocator.SKeyModelFileName, ModelLocator.SKeyLabelsFileName,
                     ModelLocator.MadmomModelFileName, ModelLocator.MadmomLabelsFileName,
                 })
        {
            File.Copy(Path.Combine(ModelLocator.FindDirectory()!, file), Path.Combine(folder.FullName, file));
        }

        return folder.FullName;
    }

    private static bool HasSKey()
    {
        using SKeyOnnxKeyDetector? skey = ModelLocator.TryCreateSKeyDetector(out _);
        return skey is not null;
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
    public void WithoutTheKeyModel_ACallerWhoWantsNoFallback_GetsNoDetector_AndTheReason()
    {
        Assert.SkipWhen(HasSKey(), "S-KEY is fetched on this machine.");

        IKeyDetector? detector = KeyDetectorFactory.CreateDefault(out string description, chromaFallback: false);

        Assert.Null(detector);
        Assert.False(string.IsNullOrWhiteSpace(description));
    }

    [Fact]
    public void WithoutTheKeyModel_TheChromaDetectorIsTheFallback_WhenAsked()
    {
        Assert.SkipWhen(HasSKey(), "S-KEY is fetched on this machine.");

        using IKeyDetector? detector = KeyDetectorFactory.CreateDefault(out string description, chromaFallback: true);

        Assert.IsType<ChromaTemplateKeyDetector>(detector);
        Assert.False(string.IsNullOrWhiteSpace(description));
    }

    [Fact]
    public void WithBothModels_AndNotItsOwn_TheDetectorIsTheFusionOfThem()
    {
        Assert.SkipUnless(HasSKey() && HasMadmom(), "S-KEY and madmom's key network are not both fetched on this machine.");

        using IKeyDetector? detector = KeyDetectorFactory.CreateDefault(WithoutItsOwnNetworks(), out string description, chromaFallback: false);

        Assert.IsType<FusedKeyDetector>(detector);
        Assert.Equal("S-KEY + madmom", description);
    }

    [Fact]
    public void AWrapper_IsGivenEachModel_AndTheFusionLeavesTheirDisposalToTheCaller()
    {
        Assert.SkipUnless(HasSKey() && HasMadmom(), "S-KEY and madmom's key network are not both fetched on this machine.");
        var wrapped = new List<IKeyDetector>();

        IKeyDetector? detector = KeyDetectorFactory.CreateDefault(WithoutItsOwnNetworks(), out _, chromaFallback: false, wrap: model =>
        {
            wrapped.Add(model);
            return model;
        });
        detector?.Dispose();

        Assert.Equal(2, wrapped.Count);
        Assert.Equal(["S-KEY", "madmom"], wrapped.Select(model => model.Name.Contains("madmom",
            StringComparison.OrdinalIgnoreCase) ? "madmom" : "S-KEY"));
        foreach (IKeyDetector model in wrapped)
        {
            model.Dispose();       // the caller's: the fusion did not (a second dispose of an ONNX session would throw if it had)
        }
    }
}
