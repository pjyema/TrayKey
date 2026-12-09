// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Tray.Platform;

namespace TrayKey.Tray.Tools;

/// <summary>A process's CPU as Windows' own performance counter reports it (<c>\Process(name)\% Processor Time</c>, a share of one core), for the
/// motion tool's number for the Desktop Window Manager, whose CPU time cannot be read from the process (dwm.exe refuses even a limited
/// query to a program that is not elevated, while the counter is open to everyone). A rate counter needs two samples:
/// <see cref="Sample"/> answers null the first time and, after that, the average since the sample before. Several processes of one name
/// are told apart by Windows with a suffix (<c>dwm#1</c>); this reads the first.</summary>
internal sealed class ProcessCpuCounter : IDisposable
{
    private const uint FormatDouble = 0x00000200;      // PDH_FMT_DOUBLE
    private const uint ValidData = 0;                  // PDH_CSTATUS_VALID_DATA
    private const uint NewData = 1;                    // PDH_CSTATUS_NEW_DATA

    private readonly IntPtr query;
    private readonly IntPtr counter;
    private bool primed;

    private ProcessCpuCounter(IntPtr query, IntPtr counter)
    {
        this.query = query;
        this.counter = counter;
    }

    /// <summary>The counter for the process called <paramref name="processName"/> (no ".exe"), or null if Windows has none to give.</summary>
    internal static ProcessCpuCounter? TryOpen(string processName)
    {
        if (Pdh.PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out IntPtr query) != 0)
        {
            return null;
        }

        if (Pdh.PdhAddEnglishCounterW(query, $@"\Process({processName})\% Processor Time", IntPtr.Zero, out IntPtr counter) != 0)
        {
            _ = Pdh.PdhCloseQuery(query);
            return null;
        }

        return new ProcessCpuCounter(query, counter);
    }

    /// <summary>Takes a sample: null the first time, then the process's average CPU since the last sample, as a percentage of one core.</summary>
    internal double? Sample()
    {
        if (Pdh.PdhCollectQueryData(query) != 0)
        {
            return null;
        }

        if (!primed)
        {
            primed = true;
            return null;
        }

        bool read = Pdh.PdhGetFormattedCounterValue(counter, FormatDouble, out _, out Pdh.CounterValue value) == 0;
        return read && value.Status is ValidData or NewData ? value.Number : null;
    }

    public void Dispose() => _ = Pdh.PdhCloseQuery(query);
}
