// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Drawing.Imaging;
using TrayKey.Tray.Animation;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Tools;

/// <summary>Measures and shows the panel in motion: <c>TrayKey.exe --motion &lt;folder&gt; --theme light|dark [--seconds 40] [--frames
/// compositor|dwmflush] [--cap 60]</c>.</summary>
/// <remarks>
/// It shows the panel on the snapshot backdrop, playing, with motion on, in one real message loop so the timer and the paints behave as in
/// the app and nothing polls, and feeds it a new set of notes every 200 ms (four chords, a new one every 1.5 s, with a little noise on
/// each note) through <see cref="InfoPanel.ShowLiveNotes"/>, and the average of the last 15 s of them every 2.5 s through
/// <see cref="InfoPanel.UpdateNotes"/>. The phases are a 5 s warm-up to let the JIT and the caches settle; the measurement, with no
/// captures (frames per second, the process's CPU as a share of one core, how many times the panel laid anything out, where a frame's time
/// goes (<see cref="FrameTimings"/>), the panel's monitor refresh rate, what ticks the frame clock and how many of its ticks were dropped
/// for finding the frame before still waiting, the Desktop Window Manager's CPU, the frames the tile drew and the bytes a frame
/// allocated); the key tile every 200 ms for 20 s as <c>motion-&lt;theme&gt;-pulses.png</c> while a steady 128 BPM beat plays with its
/// breakdown and its drop (<see cref="PulseScript"/>); and 60 screen frames 50 ms apart as
/// <c>motion-&lt;theme&gt;-NN.png</c> with contact sheets of the notes and of the key tile, the key changing to a provisional one a
/// quarter of a second in and settling two seconds in. A percentage of one core is process CPU time over wall time, the unit of
/// <c>tools/measure-idle.ps1</c>; it excludes dwm.exe, whose work rises by about 10 % of a core while anything on screen moves, whatever draws it,
/// and the report gives that a line of its own. Each line of the report is one fact, in words <c>tools/measure-perf.ps1</c> reads. Leave
/// the machine alone while it runs: it shows windows on screen. The beat plays through a real <see cref="LivePulse"/> and madmom's beat
/// follower when its file is there, so the CPU figure is the light's too.
/// </remarks>
internal static class MotionRunner
{
    private const int WarmUpSeconds = 5;
    private const int FrameCount = 60;
    private const int KeyChangesAt = 5;       // frames into the capture: a quarter of a second
    private const int KeySettlesAt = 40;      // two seconds
    private const int FrameSpacing = 50;
    private const int FeedEvery = 200;
    private const int LongViewEvery = 2500;
    private const int LongViewFeeds = 15_000 / FeedEvery;
    private const int Margin = 48;
    private const int PulseSheetEvery = 200;        // milliseconds between the key tile's pictures for the pulse sheet
    private const int PulseSheetFrames = 100;       // 20 s of them: a whole cycle of the script, its beat, its breakdown and its drop

    private enum Phase
    {
        WarmUp,
        Measuring,
        Pulses,
        Capturing,
    }

    /// <summary>Runs the phases and prints what they found; <paramref name="light"/> false is the same run with the light off, for its
    /// cost by difference. Returns the process's exit code.</summary>
    public static int Run(string folder, bool dark, bool highContrast, int seconds, bool light = true)
    {
        Directory.CreateDirectory(folder);
        WindowsTheme.ForcedDark = dark;
        WindowsTheme.ForcedHighContrast = highContrast;
        string theme = highContrast ? "high-contrast" : dark ? "dark" : "light";
        Color backdropColour = SnapshotRunner.BackdropColour(dark);

        if (!MotionPreference.WindowsAnimates())
        {
            Console.WriteLine("Windows' Animation effects is off on this PC, so the panel will not move: nothing to measure. Turn it on in " +
                "Settings > Accessibility > Visual effects.");
        }

        using Form backdrop = SnapshotRunner.CreateStage(backdropColour);
        Rectangle stage = backdrop.Bounds;
        using var panel = new InfoPanel { StaysOpen = true, StartPosition = FormStartPosition.Manual };
        var script = new PulseScript();
        LightFollows follows = light ? LightFollows.Beat : LightFollows.Off;
        panel.UsePulse(light ? script.Pulse : null);
        backdrop.Show();
        panel.ShowState(SnapshotRunner.Playing() with { Animate = true, LightFollows = follows });
        panel.Location = new Point(stage.Left + Margin, stage.Top + Margin);
        panel.Show();

        Console.WriteLine(light
            ? $"The beat the light follows: {PulseScript.Bpm:0} BPM, {PulseScript.CycleSeconds:0} s cycles, followed by {script.FollowerName}."
            : "The light is off (--no-light): the same run without it, for the cost of the light by difference.");
        var run = new Measurement(panel, backdrop, stage, seconds, script, follows);
        using var driver = new System.Windows.Forms.Timer { Interval = FrameSpacing };

        // A tick runs inside the message loop, where an exception would meet WinForms' own dialog and never reach Program: this one is carried out.
        ScreenUnavailableException? unavailable = null;
        driver.Tick += (_, _) =>
        {
            try
            {
                run.Tick();
            }
            catch (ScreenUnavailableException exception)
            {
                unavailable = exception;
                backdrop.Close();       // the backdrop is the application context's main form: closing it ends the message loop
            }
        };
        driver.Start();
        Application.Run(new ApplicationContext(backdrop));
        driver.Stop();
        if (unavailable is not null)
        {
            throw unavailable;
        }

        run.Report(folder, theme, backdropColour, panel.DeviceDpi);
        return 0;
    }

    private sealed class Measurement(InfoPanel panel, Form backdrop, Rectangle stage, int seconds, PulseScript script, LightFollows follows)
    {
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Random random = new(7);
        private readonly Queue<double[]> recent = new();
        private readonly List<long> perSecond = [];
        private readonly List<(Bitmap Whole, Bitmap Notes, Bitmap Tile)> frames = [];
        private readonly List<Bitmap> pulseTiles = [];
        private double pulseStart;

        private Phase phase = Phase.WarmUp;
        private double lastFeed = -FeedEvery;
        private double lastLong = double.NegativeInfinity;
        private double phaseStart;
        private long frameAtSecond;
        private double nextSecond;
        private TimeSpan cpuAtStart;
        private long framesAtStart;
        private int layoutsAtStart;
        private double measuredSeconds;
        private double cpuSeconds;
        private long framesMeasured;
        private int layoutsMeasured;
        private int spoiled;
        private readonly FrameTimings timings = AttachedTo(panel);
        private long allocatedAtStart;
        private long allocatedBytes;
        private long tileDrawnAtStart;
        private long tileDrawn;
        private long barsDrawnAtStart;
        private long barsDrawn;
        private readonly ProcessCpuCounter? dwmCounter = OpenDwmCounter();
        private double? dwmCpuPercent;
        private int? refreshHertz;
        private long coalescedAtStart;
        private long coalescedTicks;
        private string frameSource = "unknown";
        private bool boosted;

        public void Tick()
        {
            double now = clock.Elapsed.TotalMilliseconds;
            script.Feed();
            if (now - lastFeed >= FeedEvery)
            {
                lastFeed = now;
                double[] energies = Chord(now / 1000);
                recent.Enqueue(energies);
                if (recent.Count > LongViewFeeds)
                {
                    recent.Dequeue();
                }

                panel.ShowLiveNotes(PitchProfile.TryCreate(energies, out PitchProfile? live) ? live : null);
                if (now - lastLong >= LongViewEvery)
                {
                    lastLong = now;
                    double[] mean = new double[PitchProfile.Count];
                    foreach (double[] feed in recent)
                    {
                        for (int i = 0; i < mean.Length; i++)
                        {
                            mean[i] += feed[i];
                        }
                    }

                    panel.UpdateNotes(PitchProfile.TryCreate(mean, out PitchProfile? longView) ? longView : null);
                }
            }

            switch (phase)
            {
                case Phase.WarmUp when now >= WarmUpSeconds * 1000:
                    phase = Phase.Measuring;
                    phaseStart = now;
                    nextSecond = now + 1000;
                    cpuAtStart = CpuTime();
                    framesAtStart = frameAtSecond = panel.Clock.Frames;
                    layoutsAtStart = panel.LayoutCount;
                    refreshHertz = DisplayRefreshRate.Of(Screen.FromControl(panel).DeviceName);
                    timings.Clear();        // the warm-up's samples are not the measurement's
                    _ = dwmCounter?.Sample();       // the rate is the average since the sample before: this one starts the measurement's window
                    tileDrawnAtStart = panel.Tile.DrawnFrames;
                    barsDrawnAtStart = panel.NotesBarsDrawn;
                    coalescedAtStart = panel.Clock.CoalescedTicks;
                    allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
                    break;

                case Phase.Measuring:
                    if (now >= nextSecond)
                    {
                        perSecond.Add(panel.Clock.Frames - frameAtSecond);
                        frameAtSecond = panel.Clock.Frames;
                        nextSecond += 1000;
                    }

                    if (now - phaseStart >= seconds * 1000)
                    {
                        measuredSeconds = (now - phaseStart) / 1000;
                        cpuSeconds = (CpuTime() - cpuAtStart).TotalSeconds;
                        framesMeasured = panel.Clock.Frames - framesAtStart;
                        layoutsMeasured = panel.LayoutCount - layoutsAtStart;
                        allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedAtStart;
                        panel.AttachTimings(null);
                        tileDrawn = panel.Tile.DrawnFrames - tileDrawnAtStart;
                        barsDrawn = panel.NotesBarsDrawn - barsDrawnAtStart;
                        coalescedTicks = panel.Clock.CoalescedTicks - coalescedAtStart;
                        frameSource = panel.Clock.SourceName;
                        boosted = panel.Clock.Boosted;
                        dwmCpuPercent = dwmCounter?.Sample();
                        dwmCounter?.Dispose();
                        phase = Phase.Pulses;
                        pulseStart = now;
                    }

                    break;

                case Phase.Pulses:
                    if (now - pulseStart >= PulseSheetEvery * pulseTiles.Count)
                    {
                        pulseTiles.Add(SnapshotRunner.Grab(Rectangle.Inflate(panel.TileScreenBounds, 8, 8)));
                    }

                    if (pulseTiles.Count == PulseSheetFrames)
                    {
                        phase = Phase.Capturing;
                    }

                    break;

                case Phase.Capturing:
                    Rectangle whole = Rectangle.Intersect(Rectangle.Inflate(panel.Bounds, Margin, Margin), stage);
                    Rectangle notes = Rectangle.Inflate(panel.NotesScreenBounds, 12, 12);
                    Rectangle tile = Rectangle.Inflate(panel.TileScreenBounds, 8, 8);
                    if (frames.Count == KeyChangesAt)
                    {
                        ChangeState(SnapshotRunner.Finding());
                    }
                    else if (frames.Count == KeySettlesAt)
                    {
                        ChangeState(SnapshotRunner.Found());
                    }

                    frames.Add((SnapshotRunner.Grab(whole), SnapshotRunner.Grab(notes), SnapshotRunner.Grab(tile)));
                    if (frames.Count == FrameCount)
                    {
                        backdrop.Close();       // the backdrop is the application context's main form: closing it ends the message loop
                    }

                    break;
            }
        }

        /// <summary>The stopwatch, attached from the first frame: its slots and their room are made during the warm-up, so the bytes a frame
        /// allocates, measured after it, are the panel's and not the stopwatch's.</summary>
        private static FrameTimings AttachedTo(InfoPanel panel)
        {
            var stopwatch = new FrameTimings();
            panel.AttachTimings(stopwatch);
            return stopwatch;
        }

        /// <summary>The Desktop Window Manager's CPU counter, opened and read once during the warm-up: opening it and the first reading take a
        /// while, and a pause at the start of the measurement would be a long frame.</summary>
        private static ProcessCpuCounter? OpenDwmCounter()
        {
            ProcessCpuCounter? counter = ProcessCpuCounter.TryOpen("dwm");
            _ = counter?.Sample();
            return counter;
        }

        private static TimeSpan CpuTime()
        {
            using Process self = Process.GetCurrentProcess();
            return self.TotalProcessorTime;
        }

        /// <summary>A new state for the panel, which lays out and, being on screen, moves back to the taskbar's edge as it does in the app:
        /// the tool puts it where it was.</summary>
        private void ChangeState(PanelState state)
        {
            Point where = panel.Location;
            panel.ShowState(state with { Animate = true, LightFollows = follows });
            panel.Location = where;
        }

        /// <summary>The four chords the prototype played, with a little noise on every note, as the energy of each pitch class.</summary>
        private double[] Chord(double seconds)
        {
            int[] roots = [9, 5, 0, 7];
            int root = roots[(int)(seconds / 1.5) % roots.Length];
            var energies = new double[PitchProfile.Count];
            for (int i = 0; i < energies.Length; i++)
            {
                int interval = (((i - root) % 12) + 12) % 12;
                double level = interval is 0 or 3 or 4 or 7 ? 0.8 : 0.15;
                energies[i] = Math.Clamp(level + (random.NextDouble() * 0.25), 0, 1);
            }

            return energies;
        }

        public void Report(string folder, string theme, Color backdropColour, int dpi)
        {
            Console.WriteLine($"Motion, {theme} theme, {measuredSeconds:0} s measured after a {WarmUpSeconds} s warm-up, {dpi / 96.0 * 100:0} " +
                $"% display scale, {Environment.ProcessorCount} logical processors.");
            Console.WriteLine($"  display refresh rate: {(refreshHertz is { } hertz ? $"{hertz} Hz" : "unknown")}");
            Console.WriteLine($"  frame source: {frameSource}, {(boosted ? "the high refresh rate asked for" : "no boost of the refresh rate")}" +
                $"{(FrameSources.CapAtSixty ? " (--cap 60: paced as on Windows' energy saver)" : string.Empty)}");
            Console.WriteLine($"  ticks coalesced: {coalescedTicks} (dropped because the frame before had not been stepped yet)");
            if (perSecond.Count > 0)
            {
                long[] sorted = [.. perSecond.Order()];
                double median = Statistics.Median([.. sorted.Select(count => (double)count)]);
                Console.WriteLine($"  frames per second: median {median:0.#}, lowest {sorted[0]}, highest {sorted[^1]} (mean " +
                    $"{framesMeasured / measuredSeconds:0.#})");
            }
            else
            {
                Console.WriteLine($"  frames: {framesMeasured} in {measuredSeconds:0.#} s");
            }

            Console.WriteLine($"  CPU: {100 * cpuSeconds / Math.Max(measuredSeconds, 0.001):0.0} % of one core (this process's CPU time over " +
                $"wall time; dwm.exe's share not included)");
            Console.WriteLine($"  dwm.exe CPU: {(dwmCpuPercent is { } dwm ? $"{dwm:0.0} % of one core" : "unavailable")}");
            Console.WriteLine($"  layouts during the measurement: {layoutsMeasured} (a frame lays nothing out)");
            Console.WriteLine($"  key tile frames drawn: {tileDrawn} of {framesMeasured} frames stepped");
            Console.WriteLine($"  notes bars drawn: {barsDrawn}");
            long bytesPerFrame = allocatedBytes / Math.Max(framesMeasured, 1);
            Console.WriteLine($"  allocated per frame: {bytesPerFrame} bytes (the UI thread's, the tool's own feeding included)");
            foreach (FrameTimings.Slot slot in timings.Summary())
            {
                Console.WriteLine($"  timing {slot.Describe()}");
            }

            for (int i = 0; i < frames.Count; i++)
            {
                string path = Path.Combine(folder, $"motion-{theme}-{i:00}.png");
                frames[i].Whole.Save(path, ImageFormat.Png);
                if (!SnapshotRunner.ShowsOnly(frames[i].Whole, backdropColour))
                {
                    spoiled++;
                }
            }

            SaveContactSheet(Path.Combine(folder, $"motion-{theme}-sheet.png"));
            SaveTileSheet(Path.Combine(folder, $"motion-{theme}-tiles.png"));
            SavePulseSheet(Path.Combine(folder, $"motion-{theme}-pulses.png"));
            Console.WriteLine($"  {frames.Count} frames written to " +
                $"{folder}{(spoiled > 0 ? $"; {spoiled} of them may show another window" : string.Empty)}");
            Console.WriteLine($"  contact sheet: {Path.Combine(folder, $"motion-{theme}-sheet.png")}");
            foreach ((Bitmap whole, Bitmap notes, Bitmap tile) in frames)
            {
                whole.Dispose();
                notes.Dispose();
                tile.Dispose();
            }
        }

        /// <summary>The key tile every 200 ms for 20 s, twenty to a row, in order: the beat's glow on each beat, the calm of the breakdown
        /// and the return with the drop.</summary>
        private void SavePulseSheet(string path)
        {
            if (pulseTiles.Count == 0)
            {
                return;
            }

            const int Columns = 20;
            const int Gap = 2;
            int width = pulseTiles[0].Width;
            int height = pulseTiles[0].Height;
            int rows = (pulseTiles.Count + Columns - 1) / Columns;
            using var sheet = new Bitmap((Columns * width) + ((Columns - 1) * Gap), (rows * height) + ((rows - 1) * Gap));
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.Magenta);
                for (int i = 0; i < pulseTiles.Count; i++)
                {
                    g.DrawImage(pulseTiles[i], (i % Columns) * (width + Gap), (i / Columns) * (height + Gap), width, height);
                }
            }

            sheet.Save(path, ImageFormat.Png);
            Console.WriteLine($"  pulse sheet: {path} (the key tile every {PulseSheetEvery} ms for {PulseSheetFrames * PulseSheetEvery / 1000} " +
                $"s, {Columns} to a row)");
            foreach (Bitmap tile in pulseTiles)
            {
                tile.Dispose();
            }
        }

        /// <summary>The key tile of every third frame from the first, in a row of twelve, in order: the tile playing, cross-fading and
        /// searching, then settling and playing.</summary>
        private void SaveTileSheet(string path)
        {
            List<Bitmap> picked = [.. frames.Where((_, index) => index % 4 == 0).Take(15).Select(frame => frame.Tile)];
            if (picked.Count == 0)
            {
                return;
            }

            const int Gap = 4;
            int width = picked[0].Width;
            int height = picked[0].Height;
            using var sheet = new Bitmap((picked.Count * width) + ((picked.Count - 1) * Gap), height);
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.Magenta);
                for (int i = 0; i < picked.Count; i++)
                {
                    g.DrawImage(picked[i], i * (width + Gap), 0, width, height);
                }
            }

            sheet.Save(path, ImageFormat.Png);
        }

        /// <summary>The notes of every fifth frame, two columns of six, in order: down the left, then down the right.</summary>
        private void SaveContactSheet(string path)
        {
            List<Bitmap> picked = [.. frames.Where((_, index) => index % 5 == 0).Select(frame => frame.Notes)];
            if (picked.Count == 0)
            {
                return;
            }

            const int Gap = 6;
            int rows = (picked.Count + 1) / 2;
            int width = picked[0].Width;
            int height = picked[0].Height;
            using var sheet = new Bitmap((2 * width) + Gap, (rows * height) + ((rows - 1) * Gap));
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.Magenta);
                for (int i = 0; i < picked.Count; i++)
                {
                    g.DrawImage(picked[i], (i / rows * (width + Gap)), (i % rows) * (height + Gap), width, height);
                }
            }

            sheet.Save(path, ImageFormat.Png);
        }
    }
}
