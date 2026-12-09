// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The self-test's update step: a copy without the optional component notes it and passes, a copy with it must load it, and a file that is
/// there but is not the component fails the step. Run before the sockets are counted, so loading is proved to hold none.</summary>
public sealed class SelfTestUpdateComponentTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("traykey-selftest-updates-");

    public void Dispose() => folder.Delete(recursive: true);

    private static (string Text, List<(bool Ok, string What)> Steps) Run(string where)
    {
        using var output = new StringWriter();
        var steps = new List<(bool, string)>();
        SelfTest.ReportUpdateComponent(output, (ok, what) => steps.Add((ok, what)), where);
        return (output.ToString(), steps);
    }

    [Fact]
    public void WithoutTheComponent_ItIsANote_AndNoStepFails()
    {
        (string text, var steps) = Run(folder.FullName);

        Assert.Contains("note  update component: not in this copy", text, StringComparison.Ordinal);
        Assert.Empty(steps);
    }

    [Fact]
    public void WithTheComponent_ItLoads_AndTheStepPasses()
    {
        (string text, var steps) = Run(AppContext.BaseDirectory);

        (bool ok, string what) = Assert.Single(steps);
        Assert.True(ok);
        Assert.Equal("update component: loaded (no check made)", what);
        Assert.Empty(text);
    }

    [Fact]
    public void AFileThatIsNotTheComponent_FailsTheStep()
    {
        File.WriteAllText(Path.Combine(folder.FullName, UpdateComponent.FileName), "not a program");

        (_, var steps) = Run(folder.FullName);

        (bool ok, string what) = Assert.Single(steps);
        Assert.False(ok);
        Assert.StartsWith("update component:", what, StringComparison.Ordinal);
    }
}
