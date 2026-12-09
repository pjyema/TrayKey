// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// ONNX Runtime's own telemetry is switched off before the first session is created, once for the process, and no other code opens a session.
/// </summary>
public class OnnxRuntimeSetupTests
{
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

    private static OnnxRuntimeSetup Recording(List<string> steps) => new(
        () => steps.Add("telemetry off"),
        (model, _) =>
        {
            steps.Add($"session of {model.Length} bytes");
            throw new InvalidOperationException("no real session in this test");
        });

    [Fact]
    public void TheTelemetryIsSwitchedOff_BeforeTheFirstSessionIsCreated()
    {
        var steps = new List<string>();

        Assert.Throws<InvalidOperationException>(() => Recording(steps).OpenSession(new byte[3]));

        Assert.Equal(["telemetry off", "session of 3 bytes"], steps);
    }

    [Fact]
    public void TheTelemetryIsSwitchedOff_OnceHoweverManySessionsFollow()
    {
        var steps = new List<string>();
        OnnxRuntimeSetup setup = Recording(steps);

        Assert.Throws<InvalidOperationException>(() => setup.OpenSession(new byte[3]));
        Assert.Throws<InvalidOperationException>(() => setup.OpenSession(new byte[5]));
        setup.EnsureConfigured();

        Assert.Equal(["telemetry off", "session of 3 bytes", "session of 5 bytes"], steps);
    }

    [Fact]
    public void TheRealSwitch_DoesNotThrow()
    {
        OnnxRuntimeSetup.Default.EnsureConfigured();
        OnnxRuntimeSetup.Default.EnsureConfigured();
    }

    [Fact]
    public void NoOtherCode_CreatesAnInferenceSession()
    {
        string source = Path.Combine(RepositoryRoot(), "src");
        string[] creators =
        [
            .. Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .Where(path => File.ReadAllText(path).Contains("new InferenceSession(", StringComparison.Ordinal))
                .Select(Path.GetFileName)
                .OfType<string>(),
        ];

        Assert.Equal(["OnnxRuntimeSetup.cs"], creators);
    }
}
