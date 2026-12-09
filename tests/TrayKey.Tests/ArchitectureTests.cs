// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Xml.Linq;
using TrayKey.Audio;
using TrayKey.Evaluation;
using TrayKey.KeyDetection;
using TrayKey.TempoDetection;

namespace TrayKey.Tests;

/// <summary>
/// The shape of the solution: Core depends on nothing, only the tray draws windows, and the code that judges the program is not part
/// of the program. Each rule is checked in the project files (what a project may reference), and for the assemblies this test project
/// can load, in their own references as well. The tray and the command line are not loaded here, so only their project files are read.
/// </summary>
public class ArchitectureTests
{
    private static readonly Assembly[] LoadableProgramAssemblies =
    [
        typeof(MusicalKey).Assembly,
        typeof(IDeviceWatcher).Assembly,
        typeof(ModelLocator).Assembly,
        typeof(SpectralFluxTempoDetector).Assembly,
    ];

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (TrayKey.slnx) is above the test's folder.");
    }

    private static XDocument Project(string name) => XDocument.Load(Path.Combine(RepositoryRoot(), "src", name, name + ".csproj"));

    private static string[] ProjectReferences(string name) =>
        [.. Project(name).Descendants("ProjectReference")
            .Select(reference => Path.GetFileNameWithoutExtension((string?)reference.Attribute("Include") ?? string.Empty))];

    /// <summary>A reference to another project of the solution, to NAudio, to ONNX Runtime or to WinForms: what Core must not have.</summary>
    private static bool IsAProjectOrAPackageOrWinForms(AssemblyName reference) =>
        reference.Name is { } name
        && (name.StartsWith("TrayKey.", StringComparison.Ordinal)
            || name.StartsWith("NAudio", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.ML.", StringComparison.Ordinal)
            || name.StartsWith("System.Windows.Forms", StringComparison.Ordinal));

    [Fact]
    public void Core_ReferencesNoProjectAndNoPackage()
    {
        XDocument core = Project("TrayKey.Core");

        Assert.Empty(core.Descendants("ProjectReference"));
        Assert.Empty(core.Descendants("PackageReference"));
        Assert.DoesNotContain(typeof(MusicalKey).Assembly.GetReferencedAssemblies(), IsAProjectOrAPackageOrWinForms);
    }

    [Fact]
    public void Evaluation_ReferencesCoreAndNothingElse()
    {
        Assert.Equal(["TrayKey.Core"], ProjectReferences("TrayKey.Evaluation"));
        Assert.Empty(Project("TrayKey.Evaluation").Descendants("PackageReference"));
        Assert.All(
            typeof(ReferenceManifest).Assembly.GetReferencedAssemblies().Where(IsAProjectOrAPackageOrWinForms),
            reference => Assert.Equal("TrayKey.Core", reference.Name));
    }

    [Theory]
    [InlineData("TrayKey.Audio")]
    [InlineData("TrayKey.Core")]
    [InlineData("TrayKey.KeyDetection")]
    [InlineData("TrayKey.TempoDetection")]
    [InlineData("TrayKey.Tray")]
    public void TheProgram_DoesNotReferenceTheCodeThatJudgesIt(string project)
    {
        Assert.DoesNotContain("TrayKey.Evaluation", ProjectReferences(project));
    }

    [Fact]
    public void TheProgramsAssemblies_DoNotReferenceTheEvaluationAssembly()
    {
        foreach (Assembly assembly in LoadableProgramAssemblies)
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => reference.Name == "TrayKey.Evaluation");
        }
    }

    [Theory]
    [InlineData("TrayKey.Audio")]
    [InlineData("TrayKey.Cli")]
    [InlineData("TrayKey.Core")]
    [InlineData("TrayKey.Evaluation")]
    [InlineData("TrayKey.KeyDetection")]
    [InlineData("TrayKey.TempoDetection")]
    public void OnlyTheTray_ReferencesWinForms(string project)
    {
        Assert.Empty(Project(project).Descendants("UseWindowsForms"));
        Assert.DoesNotContain("TrayKey.Tray", ProjectReferences(project));
    }

    [Fact]
    public void TheAssembliesThatAreLoadedHere_ReferenceNoWindowsFormsAssembly()
    {
        foreach (Assembly assembly in LoadableProgramAssemblies.Append(typeof(ReferenceManifest).Assembly))
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(),
                reference => reference.Name is "System.Windows.Forms" or "System.Windows.Forms.Primitives");
        }
    }

    [Fact]
    public void TheTray_IsTheOneProjectThatUsesWinForms()
    {
        Assert.Single(Project("TrayKey.Tray").Descendants("UseWindowsForms"), element => element.Value == "true");
    }
}
