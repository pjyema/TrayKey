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
