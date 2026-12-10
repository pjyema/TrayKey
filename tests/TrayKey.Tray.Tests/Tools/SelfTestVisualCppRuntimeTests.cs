// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The self-test's Visual C++ step: a released (self-contained) copy fails without the four runtime files beside it, passes with them,
/// and a build that uses the machine's .NET only notes it.</summary>
public sealed class SelfTestVisualCppRuntimeTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("traykey-selftest-vcrt-");

    public void Dispose() => folder.Delete(recursive: true);

    private void Touch(string name) => File.WriteAllBytes(Path.Combine(folder.FullName, name), []);

    private (string Text, List<(bool Ok, string What)> Steps) Run()
    {
        using var output = new StringWriter();
        var steps = new List<(bool, string)>();
        SelfTest.ReportVisualCppRuntime(output, (ok, what) => steps.Add((ok, what)), folder.FullName);
        return (output.ToString(), steps);
    }

    [Fact]
    public void ABuildOnTheMachinesDotNet_OnlyNotesIt()
    {
        (string text, var steps) = Run();

        Assert.Contains("note  Visual C++ runtime", text, StringComparison.Ordinal);
        Assert.Empty(steps);
    }

    [Fact]
    public void AReleasedCopyWithoutTheFiles_Fails_AndNamesThem()
    {
        Touch("hostfxr.dll");
        Touch("vcruntime140.dll");

        (_, var steps) = Run();

        (bool ok, string what) = Assert.Single(steps);
        Assert.False(ok);
        Assert.Contains("vcruntime140_1.dll, msvcp140.dll, msvcp140_1.dll", what, StringComparison.Ordinal);
    }

    [Fact]
    public void AReleasedCopyWithTheFiles_Passes()
    {
        Touch("hostfxr.dll");
        foreach (string file in SelfTest.VisualCppRuntimeFiles)
        {
            Touch(file);
        }

        (_, var steps) = Run();

        Assert.Equal([(true, "Visual C++ runtime: beside the app")], steps);
    }
}
