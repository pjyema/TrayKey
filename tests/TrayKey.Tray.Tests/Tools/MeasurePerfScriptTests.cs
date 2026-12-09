// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace TrayKey.Tray.Tests;

/// <summary>
/// <c>tools/measure-perf.ps1</c> reads what <c>--motion</c> prints. The two must agree on the words, so these tests give the script a
/// report built from the same <see cref="FrameTimings.Slot.Describe"/> the tool prints its timing lines with, beside the lines as
/// <see cref="MotionRunner"/> writes them.
/// </summary>
public class MeasurePerfScriptTests
{
    private static readonly string[] ReportLines =
    [
        "The beat the light follows: 128 BPM, 20 s cycles, followed by madmom's online beat follower.",
        "Motion, dark theme, 20 s measured after a 5 s warm-up, 200 % display scale, 14 logical processors.",
        "  display refresh rate: 120 Hz",
        "  frames per second: median 119.5, lowest 101, highest 121 (mean 118.9)",
        "  CPU: 9.9 % of one core (this process's CPU time over wall time; dwm.exe's share not included)",
        "  dwm.exe CPU: 3.1 % of one core",
        "  layouts during the measurement: 0 (a frame lays nothing out)",
        "  key tile frames drawn: 2398 of 2402 frames stepped",
        "  notes bars drawn: 5120",
        "  allocated per frame: 1234 bytes (the UI thread's, the tool's own feeding included)",
        "  timing " + new FrameTimings.Slot("Tick", 2402, 0.4, 1.25, 3.5).Describe(),
        "  timing " + new FrameTimings.Slot("frame interval", 2401, 8.33, 8.9, 41.2).Describe(),
        "  timing " + new FrameTimings.Slot("NotesView.Step", 2402, 0.12, 0.35, 1.8).Describe(),
        "  60 frames written to C:\\Temp\\motion",
        "  contact sheet: C:\\Temp\\motion\\motion-dark-sheet.png",
    ];

    /// <summary>What the script makes of a report, as the JSON it prints; the test is skipped where PowerShell 7 is not installed.</summary>
    private static async Task<JsonElement> ParseAsync(IEnumerable<string> lines)
    {
        string script = Path.Combine(ResourcesTests.RepositoryRoot(), "tools", "measure-perf.ps1");
        string report = Path.Combine(Path.GetTempPath(), $"kft-motion-report-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(report, lines, TestContext.Current.CancellationToken);
        try
        {
            var start = new ProcessStartInfo("pwsh", ["-NoProfile", "-File", script, "-ParseMotion", report])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            Process? process;
            try
            {
                process = Process.Start(start);
            }
            catch (Win32Exception)
            {
                Assert.Skip("PowerShell 7 (pwsh) is not installed here, so the measuring script could not be run.");
                return default;
            }

            using (process)
            {
                Assert.NotNull(process);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
                limit.CancelAfter(TimeSpan.FromMinutes(2));
                Task<string> output = process.StandardOutput.ReadToEndAsync(limit.Token);
                Task<string> errors = process.StandardError.ReadToEndAsync(limit.Token);
                await process.WaitForExitAsync(limit.Token);
                Assert.True(process.ExitCode == 0, $"measure-perf.ps1 -ParseMotion failed: {await errors}");
                using JsonDocument json = JsonDocument.Parse(await output);
                return json.RootElement.Clone();
            }
        }
        finally
        {
            File.Delete(report);
        }
    }

    [Fact]
    public async Task TheScript_ReadsEveryFactFromTheReportTheToolPrints()
    {
        JsonElement run = await ParseAsync(ReportLines);

        Assert.Equal("dark", run.GetProperty("theme").GetString());
        Assert.Equal(20, run.GetProperty("seconds").GetInt32());
        Assert.Equal(200, run.GetProperty("scalePercent").GetInt32());
        Assert.Equal(14, run.GetProperty("logicalProcessors").GetInt32());
        Assert.Equal(120, run.GetProperty("refreshHz").GetInt32());
        Assert.Equal(119.5, run.GetProperty("fpsMedian").GetDouble(), 6);
        Assert.Equal(101, run.GetProperty("fpsLowest").GetInt32());
        Assert.Equal(121, run.GetProperty("fpsHighest").GetInt32());
        Assert.Equal(118.9, run.GetProperty("fpsMean").GetDouble(), 6);
        Assert.Equal(9.9, run.GetProperty("cpuPercent").GetDouble(), 6);
        Assert.Equal(3.1, run.GetProperty("dwmCpuPercent").GetDouble(), 6);
        Assert.Equal(0, run.GetProperty("layouts").GetInt32());
        Assert.Equal(2398, run.GetProperty("tileFramesDrawn").GetInt32());
        Assert.Equal(2402, run.GetProperty("framesStepped").GetInt32());
        Assert.Equal(5120, run.GetProperty("notesBarsDrawn").GetInt32());
        Assert.Equal(1234, run.GetProperty("allocatedBytesPerFrame").GetInt32());
        Assert.False(run.GetProperty("animationEffectsOff").GetBoolean());
    }

    [Fact]
    public async Task TheScript_ReadsEachTimingSlotByName()
    {
        JsonElement timings = (await ParseAsync(ReportLines)).GetProperty("timings");

        JsonElement interval = timings.GetProperty("frame interval");
        Assert.Equal(2401, interval.GetProperty("count").GetInt32());
        Assert.Equal(8.33, interval.GetProperty("p50").GetDouble(), 6);
        Assert.Equal(8.9, interval.GetProperty("p95").GetDouble(), 6);
        Assert.Equal(41.2, interval.GetProperty("max").GetDouble(), 6);
        Assert.Equal(1.25, timings.GetProperty("Tick").GetProperty("p95").GetDouble(), 6);
        Assert.Equal(0.12, timings.GetProperty("NotesView.Step").GetProperty("p50").GetDouble(), 6);
    }

    [Fact]
    public async Task TheScript_NoticesThatWindowsAnimationEffectsIsOff()
    {
        string[] lines =
        [
            "Windows' Animation effects is off on this PC, so the panel will not move: nothing to measure.",
            .. ReportLines,
        ];

        Assert.True((await ParseAsync(lines)).GetProperty("animationEffectsOff").GetBoolean());
    }

    [Fact]
    public async Task TheScript_LeavesOutWhatTheReportDoesNotSay_RatherThanGuessing()
    {
        string[] lines = [.. ReportLines.Where(line => !line.Contains("dwm.exe CPU", StringComparison.Ordinal))];

        JsonElement run = await ParseAsync(lines);

        Assert.Equal(JsonValueKind.Null, run.GetProperty("dwmCpuPercent").ValueKind);
        Assert.Equal(9.9, run.GetProperty("cpuPercent").GetDouble(), 6);
    }
}
