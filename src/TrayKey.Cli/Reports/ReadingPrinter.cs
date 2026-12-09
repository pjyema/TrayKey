// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;

namespace TrayKey.Cli.Reports;

/// <summary>Prints readings, collapsing repeated idle and buffering lines into one.</summary>
internal sealed class ReadingPrinter
{
    private ListeningState? lastState;

    public void Print(string timestamp, ListeningReading reading)
    {
        if (reading.StartedNewSegment)
        {
            Console.WriteLine($"{timestamp}  -- new music (a pause, a gap or a new track): starting over --");
        }

        switch (reading.State)
        {
            case ListeningState.Idle when lastState != ListeningState.Idle:
                Console.WriteLine($"{timestamp}  (no audio playing)");
                break;

            case ListeningState.Quiet when lastState != ListeningState.Quiet:
                Console.WriteLine($"{timestamp}  (quiet: key held)");
                break;

            case ListeningState.Buffering when lastState != ListeningState.Buffering || reading.StartedNewSegment:
                Console.WriteLine(string.Create(
                    CultureInfo.InvariantCulture, $"{timestamp}  buffering... ({reading.WindowSeconds:F1} s)"));
                break;

            case ListeningState.Listening:
                Console.WriteLine($"{timestamp}  {ReadingFormatter.Describe(reading)}");
                break;
        }

        lastState = reading.State;
    }
}
