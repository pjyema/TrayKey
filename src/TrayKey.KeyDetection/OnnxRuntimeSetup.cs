// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using Microsoft.ML.OnnxRuntime;

namespace TrayKey.KeyDetection;

/// <summary>
/// Opens ONNX Runtime sessions for the key detectors, after switching off the runtime's own telemetry, which would otherwise be sent from the
/// first session on. The app makes no network call of its own, so this is the one place a library could have made one. Both detectors open
/// their session here and nowhere else, so the switch-off cannot be skipped.
/// </summary>
internal sealed class OnnxRuntimeSetup(Action turnTelemetryOff, Func<byte[], SessionOptions, InferenceSession> createSession)
{
    private readonly Lock gate = new();
    private bool configured;

    /// <summary>What the detectors use: the runtime's own switch and its own sessions.</summary>
    public static OnnxRuntimeSetup Default { get; } = new(
        static () => OrtEnv.Instance().DisableTelemetryEvents(),
        static (model, options) => new InferenceSession(model, options));

    private static readonly Lazy<string?> RuntimeProblem = new(static () => LoadProblem(static () => OrtEnv.Instance()));

    /// <summary>Whether ONNX Runtime's native library loads in this process; when it does not, <paramref name="reason"/> says why. A copy
    /// that lacks a file the library needs (the Visual C++ runtime it is built against, on a Windows that has none) fails in a type
    /// initializer, which no later call can recover from, so the detectors ask this before they touch the runtime and the app falls back to
    /// its basic detector instead of stopping. Asked once for the process.</summary>
    public static bool TryLoadRuntime(out string reason)
    {
        reason = RuntimeProblem.Value ?? string.Empty;
        return RuntimeProblem.Value is null;
    }

    /// <summary>What went wrong when <paramref name="load"/> touched the native library, or <c>null</c> when it loaded.</summary>
    internal static string? LoadProblem(Action load)
    {
        try
        {
            load();
            return null;
        }
        catch (Exception exception) when (exception is TypeInitializationException or DllNotFoundException or BadImageFormatException
                                              or EntryPointNotFoundException)
        {
            Exception cause = exception;
            while (cause is TypeInitializationException { InnerException: { } inner })
            {
                cause = inner;
            }

            return $"ONNX Runtime could not be loaded ({cause.GetType().Name}: {cause.Message}). The app folder may be missing a file it needs, " +
                   "such as the Visual C++ runtime (vcruntime140.dll).";
        }
    }

    /// <summary>Switches the telemetry off, once for the process however many sessions follow.</summary>
    public void EnsureConfigured()
    {
        lock (gate)
        {
            if (!configured)
            {
                turnTelemetryOff();
                configured = true;
            }
        }
    }

    /// <summary>
    /// A session for <paramref name="model"/> (the bytes of the model file, which are the ones <see cref="KnownModels"/> checked) that runs on
    /// one thread each way: the models are small and run on a window of audio every few seconds, and a thread pool would add wake-ups to a
    /// tray app that is meant to disappear when idle without making a run measurably faster.
    /// </summary>
    public InferenceSession OpenSession(byte[] model)
    {
        EnsureConfigured();
        using var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            InterOpNumThreads = 1,
            IntraOpNumThreads = 1,
        };

        return createSession(model, options);
    }
}
