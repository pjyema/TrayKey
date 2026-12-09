// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using TrayKey.Tray.App;
using TrayKey.Tray.Flyout;
using TrayKey.Tray.Onboarding;
using TrayKey.Tray.Preferences;
using TrayKey.Tray.Styling;

namespace TrayKey.Tray.Tools;

/// <summary>Films how the app's windows open: <c>TrayKey.exe --opening &lt;folder&gt; --theme light|dark|high-contrast [--language
/// en|es|qps-ploc]</c>.</summary>
/// <remarks>
/// For each opening a thread of its own takes pictures of the screen round the window, one after another as fast as the screen can be read, from
/// before the window is shown to 400 ms after, and one more 600 ms after. <see cref="OpeningAnalysis"/> says which of them show something that is
/// neither the screen before nor the finished window (white patches, controls painted one by one), and the report has a line for each
/// opening: how many pictures, how many were foreign, the worst of them and when the window first looked finished. The pictures that were
/// foreign, and the screen before and after, are saved as PNGs. The windows are shown on a plain backdrop over the working area, so what the
/// person has open does not matter; it flashes windows on screen for about 15 s, so leave the machine alone while it runs. A screen can be read
/// only about every 20-40 ms, so a flash shorter than that can be missed: a run that shows none is no proof, only no evidence.
/// </remarks>
internal static class OpeningFilm
{
    /// <summary>How far, in logical pixels, a window rises into its place as it opens; the analysis allows the finished window to be that
    /// much lower on the way.</summary>
    internal const int RiseLogicalPixels = PanelRise.LogicalPixels;

    private const int FilmMilliseconds = 400;
    private const int FinalMilliseconds = 600;
    private const int Margin = 64;
    private const int Runs = 4;

    private readonly record struct Opening(string Name, int Frames, int Foreign, double Worst, double? WholeAt);

    public static int Run(string folder, bool dark, bool highContrast)
    {
        Directory.CreateDirectory(folder);
        WindowsTheme.ForcedDark = dark;
        WindowsTheme.ForcedHighContrast = highContrast;
        Rectangle work = Screen.PrimaryScreen!.WorkingArea;
        using var stage = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = work,
            BackColor = SnapshotRunner.BackdropColour(dark),
            ShowInTaskbar = false,
        };
        stage.Show();
        stage.Activate();
        Cursor.Position = new Point(work.Left + 8, work.Top + 8);       // not resting on the taskbar, whose tooltip would be in the pictures
        Pump(500);

        var openings = new List<Opening>();
        int rise = LogicalUnits.ToDevice(RiseLogicalPixels, stage.DeviceDpi);
        int margin = LogicalUnits.ToDevice(Margin, stage.DeviceDpi);
        Point trayCorner = PanelPlacement.TrayCorner(Screen.PrimaryScreen.Bounds, work);

        for (int run = 1; run <= Runs; run++)
        {
            // A new panel each time: the first opening of one is the slow one, and a flash lasts a frame or two of the film, so one run can miss it.
            using var panel = new InfoPanel { RiseWhateverTheMotion = true };
            panel.ShowState(SnapshotRunner.Playing());
            panel.LayOutPending();
            Rectangle nearTray = Rectangle.Intersect(
                work, new Rectangle(work.Right - panel.Width - (2 * margin), work.Bottom - panel.Height - (2 * margin), panel.Width + (2 * margin),
                    panel.Height + (2 * margin)));
            openings.Add(Film(folder, $"panel-first {run}", nearTray, rise, () => panel.ShowNearTray(trayCorner)));
            panel.Hide();
            Pump(500);
            openings.Add(Film(folder, $"panel-again {run}", nearTray, rise, () => panel.ShowNearTray(trayCorner)));
            panel.Hide();
            Pump(500);

            var place = new Point(work.Left + ((work.Width - panel.Width) / 2), work.Top + margin);
            panel.Pinned = true;
            panel.PinnedPlace = place;
            Rectangle there = Rectangle.Intersect(work, Rectangle.Inflate(new Rectangle(place, panel.Size), margin, margin));
            openings.Add(Film(folder, $"panel-pinned {run}", there, rise: 0, () => panel.ShowNearTray(trayCorner)));
            panel.Pinned = false;
            panel.Hide();
            Pump(300);
        }

        for (int run = 1; run <= 2; run++)
        {
            using var settings = new SettingsWindow(new TraySettings { PanelHotkey = TraySettings.DefaultPanelHotkey }, startWithWindows: true,
                (_, _) => null, null);
            openings.Add(Film(folder, $"settings {run}", work, rise: 0, () =>
            {
                settings.Show();
                settings.Activate();
            }));
            settings.Hide();
            Pump(300);
        }

        var facts = new WelcomeFacts(KeyModelPresent: true, TraySettings.DefaultPanelHotkey, CopyHotkey: null);
        for (int run = 1; run <= 2; run++)
        {
            using var welcome = new WelcomeWindow(facts, new TraySettings { PanelHotkey = facts.PanelHotkey }, startWithWindows: true,
                openTaskbarSettings: () => true);
            openings.Add(Film(folder, $"welcome {run}", work, rise: 0, () =>
            {
                welcome.Show();
                welcome.Activate();
            }));
            welcome.Hide();
            Pump(300);
        }

        foreach (Opening opening in openings)
        {
            string wholeAt = opening.WholeAt is { } at ? string.Create(CultureInfo.InvariantCulture, $"{at:F0} ms") : "never";
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"opening {opening.Name}: frames {opening.Frames}, foreign {opening.Foreign}, worst {opening.Worst:P1}, whole at {wholeAt}"));
        }

        return openings.Any(opening => opening.Foreign > 0) ? 1 : 0;
    }

    private static Opening Film(string folder, string name, Rectangle region, int rise, Action show)
    {
        using Bitmap beforePicture = SnapshotRunner.Grab(region);
        var taken = new List<(long At, Bitmap Picture)>();
        bool stop = false;
        var camera = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                Bitmap picture = SnapshotRunner.Grab(region);
                lock (taken)
                {
                    taken.Add((Stopwatch.GetTimestamp(), picture));
                }
            }
        })
        {
            IsBackground = true,
            Name = "opening film",
        };

        camera.Start();
        long shownAt = Stopwatch.GetTimestamp();
        show();
        PumpUntil(shownAt, FilmMilliseconds);
        Volatile.Write(ref stop, true);
        camera.Join();
        PumpUntil(shownAt, FinalMilliseconds);
        using Bitmap finalPicture = SnapshotRunner.Grab(region);

        var before = Pixels.From(beforePicture);
        var final = Pixels.From(finalPicture);
        int foreign = 0;
        double worst = 0;
        double? wholeAt = null;
        int frames = 0;
        foreach ((long at, Bitmap picture) in taken)
        {
            using (picture)
            {
                if (at < shownAt)
                {
                    continue;      // taken before the window was asked for: the screen as it was
                }

                frames++;
                var frame = Pixels.From(picture);
                double share = OpeningAnalysis.ForeignShareOf(before, frame, final, rise);
                double milliseconds = Stopwatch.GetElapsedTime(shownAt, at).TotalMilliseconds;
                worst = Math.Max(worst, share);
                if (share > OpeningAnalysis.ForeignShare)
                {
                    foreign++;
                    string file = string.Create(CultureInfo.InvariantCulture, $"{name.Replace(' ', '-')}-{milliseconds:F0}ms.png");
                    picture.Save(Path.Combine(folder, file), ImageFormat.Png);
                }

                if (wholeAt is null && OpeningAnalysis.IsWhole(frame, final))
                {
                    wholeAt = milliseconds;
                }
            }
        }

        beforePicture.Save(Path.Combine(folder, $"{name.Replace(' ', '-')}-before.png"), ImageFormat.Png);
        finalPicture.Save(Path.Combine(folder, $"{name.Replace(' ', '-')}-final.png"), ImageFormat.Png);
        return new Opening(name, frames, foreign, worst, wholeAt);
    }

    private static void Pump(int milliseconds) => PumpUntil(Stopwatch.GetTimestamp(), milliseconds);

    private static void PumpUntil(long startTicks, int milliseconds)
    {
        while (Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
    }
}
