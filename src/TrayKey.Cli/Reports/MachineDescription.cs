// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using Microsoft.Win32;
using TrayKey.KeyDetection;

namespace TrayKey.Cli.Reports;

/// <summary>Names the machine an evaluation ran on, for its report: ONNX Runtime's kernels take other paths on other instruction sets, so
/// a comparison between two machines says so.</summary>
internal static class MachineDescription
{
    /// <summary>The CPU, its thread count, the OS, and the .NET and ONNX Runtime versions.</summary>
    public static string Current { get; } =
        $"{ProcessorName()}, {Environment.ProcessorCount} threads; {RuntimeInformation.OSDescription.Trim()}; " +
        $".NET {Environment.Version}; ONNX Runtime {SKeyOnnxKeyDetector.RuntimeVersion}";

    private static string ProcessorName()
    {
        string? name = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string;
        return (name ?? Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unknown CPU").Trim();
    }
}
