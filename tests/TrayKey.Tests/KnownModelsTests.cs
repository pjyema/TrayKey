// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.RegularExpressions;
using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// Only the pinned model files are loaded, and only from the places the app looks: beside the executable and in the source checkout it was built
/// in. A swapped file is refused with a reason and the app goes on as when the file is missing.
/// </summary>
public sealed partial class KnownModelsTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("kft-known-models-");

    public void Dispose() => folder.Delete(recursive: true);

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, ModelLocator.SolutionFileName)))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root is above the test's folder.");
    }

    private string Write(string relativePath, string content = "not a model")
    {
        string path = Path.Combine(folder.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [GeneratedRegex(@"'(?<name>[^']+)'\s*=\s*'(?<hash>[0-9a-f]{64})'")]
    private static partial Regex Pin();

    [Fact]
    public void TheHashes_AreTheOnesTheFetchScriptPins()
    {
        string script = File.ReadAllText(Path.Combine(RepositoryRoot(), "models", "fetch-models.ps1"));
        Dictionary<string, string> pinned = Pin().Matches(script).GroupBy(match => match.Groups["name"].Value)
            .ToDictionary(group => group.Key, group => group.Select(match => match.Groups["hash"].Value).Distinct().Single());

        Assert.Equal(11, KnownModels.Hashes.Count);
        foreach ((string name, string hash) in KnownModels.Hashes)
        {
            Assert.True(pinned.TryGetValue(name, out string? inScript), $"{name} is not pinned in models/fetch-models.ps1");
            Assert.Equal(inScript, hash);
        }
    }

    [Fact]
    public void AFileThatIsNotThePinnedOne_IsAnUnexpectedFile()
    {
        string reason = KnownModels.Check(Write("skey.onnx"))!;

        Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
        Assert.Contains("skey.onnx", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileOfAnotherName_IsNotAModelAtAll()
    {
        Assert.Contains("unexpected file", KnownModels.Check(Write("other.onnx"))!, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileThatIsNotThere_IsAnUnexpectedFileToo()
    {
        Assert.Contains("unexpected file", KnownModels.Check(Path.Combine(folder.FullName, "skey.onnx"))!, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRealFiles_AreAccepted_AndOneTamperedByte_IsRefused()
    {
        string? models = ModelLocator.FindDirectory();
        Assert.SkipWhen(
            models is null || KnownModels.Hashes.Keys.Any(name => !File.Exists(Path.Combine(models, name))),
            "The models are not fetched on this machine.");

        foreach (string name in KnownModels.Hashes.Keys)
        {
            Assert.Null(KnownModels.Check(Path.Combine(models!, name)));
        }

        string copy = Path.Combine(folder.FullName, "skey.onnx");
        byte[] bytes = File.ReadAllBytes(Path.Combine(models!, "skey.onnx"));
        bytes[bytes.Length / 2] ^= 0x01;
        File.WriteAllBytes(copy, bytes);

        Assert.Contains("unexpected file", KnownModels.Check(copy)!, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileThatIsNotThePinnedOne_GivesNoBytes()
    {
        Assert.False(KnownModels.TryRead(Write("skey.onnx"), out byte[]? content, out string reason));

        Assert.Null(content);
        Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBytesGiven_AreTheOnesThatWereChecked_NotTheFileAsItIsLater()
    {
        string? models = ModelLocator.FindDirectory();
        Assert.SkipWhen(models is null || !File.Exists(Path.Combine(models, "skey-keys.json")), "The models are not fetched on this machine.");
        string copy = Path.Combine(folder.FullName, "skey-keys.json");
        File.Copy(Path.Combine(models!, "skey-keys.json"), copy);

        Assert.True(KnownModels.TryRead(copy, out byte[]? content, out string reason), reason);
        File.WriteAllText(copy, "swapped after the check");

        Assert.Equal(File.ReadAllBytes(Path.Combine(models!, "skey-keys.json")), content);
    }

    [Fact]
    public void ADetectorFromTheCheckedBytes_NeedsNoFileAfterwards_AndIsTheSameAsOneFromTheFile()
    {
        string? models = ModelLocator.FindDirectory();
        Assert.SkipWhen(
            models is null || !File.Exists(Path.Combine(models, "skey.onnx")) || !File.Exists(Path.Combine(models, "skey-keys.json")),
            "S-KEY is not fetched on this machine.");
        using SKeyOnnxKeyDetector? fromFiles = ModelLocator.TryCreateSKeyDetector(models, out string reason);
        Assert.True(fromFiles is not null, reason);
        string copy = Path.Combine(folder.FullName, "models");
        Directory.CreateDirectory(copy);
        File.Copy(Path.Combine(models!, "skey.onnx"), Path.Combine(copy, "skey.onnx"), overwrite: true);
        File.Copy(Path.Combine(models!, "skey-keys.json"), Path.Combine(copy, "skey-keys.json"), overwrite: true);

        using SKeyOnnxKeyDetector? fromCopy = ModelLocator.TryCreateSKeyDetector(copy, out reason);
        Assert.True(fromCopy is not null, reason);
        File.Delete(Path.Combine(copy, "skey.onnx"));
        File.Delete(Path.Combine(copy, "skey-keys.json"));

        Assert.Equal(fromFiles!.Identity, fromCopy!.Identity);
        float[] tone =
        [
            .. Enumerable.Range(0, fromCopy.MinimumSampleCount + 100)
                .Select(i => 0.3f * MathF.Sin(2 * MathF.PI * 440 * i / fromCopy.RequiredSampleRate)),
        ];
        Assert.True(fromCopy.TryAnalyze(tone, out _));       // the session was made from the bytes: the files are gone
    }

    [Fact]
    public void TheSKeyDetector_IsNotCreatedFromAnUnexpectedFile()
    {
        Write("models/skey.onnx");
        Write("models/skey-keys.json", "[]");

        Assert.Null(ModelLocator.TryCreateSKeyDetector(Path.Combine(folder.FullName, "models"), out string reason));
        Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TrayKeysOwnDetector_IsNotCreatedFromAnUnexpectedFile_AndTheReasonIsKept()
    {
        Write("models/traykey-key.onnx");
        string models = Path.Combine(folder.FullName, "models");

        Assert.Null(ModelLocator.TryCreateTrayKeyDetector(models, out string reason));
        Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
        Assert.Null(KeyDetectorFactory.CreateDefault(models, out string description, chromaFallback: false));
        Assert.Contains(reason, description, StringComparison.Ordinal);
    }

    [Fact]
    public void MadmomsDetector_IsNotCreatedFromAnUnexpectedFile()
    {
        Write("models/madmom-key.onnx");
        Write("models/madmom-key-keys.json", "[]");

        Assert.Null(ModelLocator.TryCreateMadmomDetector(Path.Combine(folder.FullName, "models"), out string reason));
        Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBeatModel_IsNotFoundWhenItIsAnUnexpectedFile()
    {
        Write("models/madmom-beats.json", "{}");

        Assert.Null(ModelLocator.TryFindBeatModel(Path.Combine(folder.FullName, "models"), out string reason));
        Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBeatModelsText_IsNotReadWhenItIsAnUnexpectedFile()
    {
        Write("models/madmom-beats.json", "{}");

        Assert.False(ModelLocator.TryReadBeatModel(Path.Combine(folder.FullName, "models"), out string json, out string reason));
        Assert.Equal(string.Empty, json);
        Assert.Contains("unexpected file", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBeatModelsText_IsNotReadWhenThereIsNoFolderOrNoFile()
    {
        Assert.False(ModelLocator.TryReadBeatModel(directory: null, out _, out string noFolder));
        Assert.False(ModelLocator.TryReadBeatModel(folder.FullName, out _, out string noFile));

        Assert.Contains("No models directory", noFolder, StringComparison.Ordinal);
        Assert.Contains("madmom-beats.json", noFile, StringComparison.Ordinal);
    }

    [Fact]
    public void TheModelsBesideTheExecutable_AreFound()
    {
        Write("app/models/skey.onnx");

        string app = Path.Combine(folder.FullName, "app");

        Assert.Equal(Path.Combine(app, "models"), ModelLocator.FindDirectory(fromEnvironment: null, app));
    }

    [Fact]
    public void AFolderWithOnlyTheAppsOwnKeyModel_IsAModelsFolder()
    {
        Write("own/models/traykey-key.onnx");

        string app = Path.Combine(folder.FullName, "own");

        Assert.Equal(Path.Combine(app, "models"), ModelLocator.FindDirectory(fromEnvironment: null, app));
    }

    [Fact]
    public void TheModelsOfTheSourceCheckout_AreFoundFromBelowIt()
    {
        Write("checkout/" + ModelLocator.SolutionFileName, "");
        Write("checkout/models/skey.onnx");
        string below = Path.Combine(folder.FullName, "checkout", "src", "Tray", "bin", "Release");
        Directory.CreateDirectory(below);

        Assert.Equal(Path.Combine(folder.FullName, "checkout", "models"), ModelLocator.FindDirectory(fromEnvironment: null, below));
    }

    [Fact]
    public void AModelsFolderInAParentThatIsNoCheckout_IsNotSearched()
    {
        Write("elsewhere/models/skey.onnx");
        string below = Path.Combine(folder.FullName, "elsewhere", "Downloads", "TrayKey");
        Directory.CreateDirectory(below);

        Assert.Null(ModelLocator.FindDirectory(fromEnvironment: null, below));
    }

    [Theory]
    [InlineData("traykey-key.onnx")]
    [InlineData("madmom-key.onnx")]
    public void AModelsFolderBesideTheApp_IsFoundByAnyKeyModelTheAppListensWith(string file)
    {
        Write("models/" + file);

        Assert.Equal(Path.Combine(folder.FullName, "models"), ModelLocator.FindDirectory(fromEnvironment: null, folder.FullName));
    }

    [Fact]
    public void ACheckoutWithNoModels_DoesNotSendTheSearchFurtherUp()
    {
        Write("outer/models/skey.onnx");
        Write("outer/inner/" + ModelLocator.SolutionFileName, "");
        string below = Path.Combine(folder.FullName, "outer", "inner", "bin");
        Directory.CreateDirectory(below);

        Assert.Null(ModelLocator.FindDirectory(fromEnvironment: null, below));
    }

    [Fact]
    public void TheEnvironmentVariable_NamesTheFolderWhenItExists()
    {
        string models = Path.Combine(folder.FullName, "chosen");
        Directory.CreateDirectory(models);

        Assert.Equal(models, ModelLocator.FindDirectory(models, folder.FullName));
        Assert.Null(ModelLocator.FindDirectory(Path.Combine(folder.FullName, "missing"), folder.FullName));
    }
}
