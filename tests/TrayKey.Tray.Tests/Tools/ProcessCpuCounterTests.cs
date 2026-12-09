// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;

namespace TrayKey.Tray.Tests;

/// <summary>
/// Windows' performance counter for a process's CPU, which the motion tool reads for the Desktop Window Manager (whose own CPU time it
/// cannot open).
/// </summary>
public class ProcessCpuCounterTests
{
    [Fact]
    public void ABusyProcess_IsReadAsUsingCpu_FromTheSecondSampleOn()
    {
        using Process self = Process.GetCurrentProcess();
        using ProcessCpuCounter? counter = ProcessCpuCounter.TryOpen(self.ProcessName);
        if (counter is null)
        {
            Assert.Skip("Windows' performance counters are not available here.");
            return;
        }

        Assert.Null(counter.Sample());       // a rate needs two samples
        long until = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * 4 / 10);
        while (Stopwatch.GetTimestamp() < until)
        {
            // spin: this process is what is being measured
        }

        double? percent = counter.Sample();

        Assert.NotNull(percent);
        Assert.InRange(percent.Value, 1, 100.0 * Environment.ProcessorCount);
    }

    [Fact]
    public void AProcessThatDoesNotExist_ReadsAsNothing_NotAsZero()
    {
        using ProcessCpuCounter? counter = ProcessCpuCounter.TryOpen("no-such-process-kft");
        if (counter is null)
        {
            Assert.Skip("Windows' performance counters are not available here.");
            return;
        }

        _ = counter.Sample();

        Assert.Null(counter.Sample());
    }
}
