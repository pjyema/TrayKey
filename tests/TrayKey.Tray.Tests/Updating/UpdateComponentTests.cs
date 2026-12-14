// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Xml.Linq;

namespace TrayKey.Tray.Tests;

/// <summary>The tray finds the optional update checker by path and never references it: without the file there is nothing, and a file that is not
/// the checker is ignored.</summary>
public sealed class UpdateComponentTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("traykey-updates-");
    private readonly List<string> log = [];

    public void Dispose() => folder.Delete(recursive: true);

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TrayKey.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (TrayKey.slnx) is above the test's folder.");
    }

    [Fact]
    public void WithoutTheFile_ThereIsNoCheckerAndNothingIsLogged()
    {
        Assert.Null(UpdateComponent.TryLoad(folder.FullName, log.Add));
        Assert.Empty(log);
    }

    [Fact]
    public void AFileThatIsNotAnAssembly_IsIgnored_WithTheReasonLogged()
    {
        File.WriteAllText(Path.Combine(folder.FullName, UpdateComponent.FileName), "not a program");

        Assert.Null(UpdateComponent.TryLoad(folder.FullName, log.Add));
        Assert.Single(log);
    }

    [Fact]
    public void AnAssemblyThatIsNotTheUpdateChecker_IsIgnored()
    {
        // Core is a real assembly with the wrong name.
        File.Copy(typeof(IUpdateChecker).Assembly.Location, Path.Combine(folder.FullName, UpdateComponent.FileName));

        Assert.Null(UpdateComponent.TryLoad(folder.FullName, log.Add));
        Assert.Contains("not the update component", Assert.Single(log), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRealComponent_IsLoadedByPathFromTheFolderItIsIn_AndIsAnUpdateChecker()
    {
        // The test project references the component, so its DLL sits in the folder the tests run from, as it would beside the installed app.
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, UpdateComponent.FileName)));

        IUpdateChecker? checker = UpdateComponent.TryLoad(AppContext.BaseDirectory, log.Add);

        Assert.NotNull(checker);
        Assert.Equal("TrayKey.Updates", checker.GetType().Assembly.GetName().Name);
        Assert.Empty(log);
    }

    [Fact]
    public void TheRealComponent_AlsoMakesTheDownloader_WithTheRunningVersion()
    {
        IUpdateDownloader? downloader = UpdateComponent.TryLoadDownloader(AppContext.BaseDirectory, "1.0.1", log.Add);

        Assert.NotNull(downloader);
        Assert.Equal("TrayKey.Updates", downloader.GetType().Assembly.GetName().Name);
        Assert.Empty(log);
    }

    [Fact]
    public void WithoutTheFile_ThereIsNoDownloaderEither()
    {
        Assert.Null(UpdateComponent.TryLoadDownloader(folder.FullName, "1.0.1", log.Add));
        Assert.Empty(log);
    }

    [Fact]
    public void AFileThatIsNotTheComponent_GivesNoDownloader_WithTheReasonLogged()
    {
        File.Copy(typeof(IUpdateChecker).Assembly.Location, Path.Combine(folder.FullName, UpdateComponent.FileName));

        Assert.Null(UpdateComponent.TryLoadDownloader(folder.FullName, "1.0.1", log.Add));
        Assert.Contains("not the update component", Assert.Single(log), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTray_DoesNotReferenceTheUpdateAssembly_SoItsDllIsNeverCopiedIntoTheApp()
    {
        XDocument project = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "TrayKey.Tray", "TrayKey.Tray.csproj"));

        Assert.DoesNotContain(project.Descendants("ProjectReference"), reference =>
            ((string?)reference.Attribute("Include") ?? string.Empty).Contains("Updates", StringComparison.Ordinal));
        Assert.DoesNotContain(
            typeof(UpdateComponent).Assembly.GetReferencedAssemblies(), reference => reference.Name == "TrayKey.Updates");
    }

    [Theory]
    [InlineData("TrayKey.Core")]
    [InlineData("TrayKey.Audio")]
    [InlineData("TrayKey.KeyDetection")]
    [InlineData("TrayKey.TempoDetection")]
    [InlineData("TrayKey.ChordDetection")]
    [InlineData("TrayKey.Cli")]
    [InlineData("TrayKey.Evaluation")]
    public void NoOtherProject_ReferencesTheUpdateAssembly(string name)
    {
        XDocument project = XDocument.Load(Path.Combine(RepositoryRoot(), "src", name, name + ".csproj"));

        Assert.DoesNotContain(project.Descendants("ProjectReference"), reference =>
            ((string?)reference.Attribute("Include") ?? string.Empty).Contains("Updates", StringComparison.Ordinal));
    }

    [Fact]
    public void TheUpdateAssembly_IsAPlainLibraryOfItsOwn_WithOnlyCoreAsAReference()
    {
        Assembly updates = typeof(TrayKey.Updates.UpdateChecker).Assembly;

        Assert.DoesNotContain(updates.GetReferencedAssemblies(), reference =>
            reference.Name is { } name
            && (name.StartsWith("System.Windows.Forms", StringComparison.Ordinal) || name.StartsWith("NAudio", StringComparison.Ordinal)));
        Assert.Contains(updates.GetReferencedAssemblies(), reference => reference.Name == "TrayKey.Core");
    }
}
