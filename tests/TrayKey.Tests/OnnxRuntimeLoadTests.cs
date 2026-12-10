// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tests;

/// <summary>
/// A copy whose native ONNX Runtime cannot load (on a Windows without the Visual C++ runtime it is built against) must fall back to the basic
/// detector with a reason, not stop: the runtime fails inside a type initializer, which the app cannot retry or recover from later.
/// </summary>
public class OnnxRuntimeLoadTests
{
    private static void ThrowAsTheRuntimeDoes() =>
        throw new TypeInitializationException(
            "Microsoft.ML.OnnxRuntime.NativeMethods",
            new DllNotFoundException("Unable to load DLL 'onnxruntime' or one of its dependencies"));

    [Fact]
    public void ALibraryThatLoads_HasNoProblem()
    {
        Assert.Null(OnnxRuntimeSetup.LoadProblem(() => { }));
    }

    [Fact]
    public void AMissingDependency_IsAProblem_NamedByItsInnermostCause()
    {
        string? problem = OnnxRuntimeSetup.LoadProblem(ThrowAsTheRuntimeDoes);

        Assert.NotNull(problem);
        Assert.Contains("DllNotFoundException", problem, StringComparison.Ordinal);
        Assert.Contains("vcruntime140.dll", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnrelatedFailure_IsNotHidden()
    {
        Assert.Throws<InvalidOperationException>(() => OnnxRuntimeSetup.LoadProblem(() => throw new InvalidOperationException("other")));
    }

    [Fact]
    public void TheRealRuntime_LoadsInTheTestProcess()
    {
        Assert.True(OnnxRuntimeSetup.TryLoadRuntime(out string reason), reason);
    }
}
