// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;
using TrayKey.TempoDetection;
using TrayKey.Tray.Animation;

namespace TrayKey.Tray.Tools;

/// <summary>A beat for the motion tool to play to the panel: a steady 128 BPM four-on-the-floor with its off-beat hats, a breakdown with only a
/// quiet pad, and a drop, over and over in 20 s, rendered as audio at 22,050 Hz, stamped with the times it would play (42 ms ahead of the
/// moment it is given, as a loopback packet is) and put in a buffer a real <see cref="LivePulse"/> reads, with madmom's beat follower when
/// its file is there (so the tool measures what the light costs) and the onsets alone when it is not. The tool does not listen to
/// anything; nothing here is in the app's own loop.</summary>
internal sealed class PulseScript
{
    internal const int Rate = 22050;
    internal const double Bpm = 128;
    internal const double CycleSeconds = 20;
    private const double BreakdownFrom = 8;
    private const double DropAt = 14;
    private const double RenderAhead = 0.042;
    private const int Block = Rate / 100;

    private readonly ListeningBuffer buffer = new(Rate, 15);
    private readonly Func<long> captureTicks;
    private readonly long startTicks;
    private readonly Random noise = new(11);
    private long rendered;

    public PulseScript(bool useModel = true, Func<long>? captureTicks = null)
    {
        this.captureTicks = captureTicks ?? PulseDriver.QueryPerformanceTicks;
        startTicks = this.captureTicks();
        IBeatFollower follower = new OnsetFollower(Rate);
        FollowerName = "the onsets alone (no beat model)";
        if (useModel && ModelLocator.TryReadBeatModel(out string json, out _))
        {
            if (BeatModel.TryParse(json, out BeatModel? model, out _))
            {
                follower = new MadmomBeatFollower(model);
                FollowerName = "madmom's online beat tracker";
            }
            else
            {
                FollowerName = "the onsets alone (the beat model could not be read)";
            }
        }

        Pulse = new LivePulse(buffer, follower, new LivePulseOptions { MaxSecondsPerAdvance = 0.5 });
    }

    public LivePulse Pulse { get; }

    public string FollowerName { get; }

    /// <summary>Renders what is due: the audio up to the moment the tool has reached, 42 ms ahead.</summary>
    public void Feed()
    {
        double nowSeconds = (captureTicks() - startTicks) / (double)TimeSpan.TicksPerSecond;
        while ((double)rendered / Rate < nowSeconds + RenderAhead)
        {
            var block = new float[Block];
            for (int i = 0; i < Block; i++)
            {
                block[i] = Sample((rendered + i) / (double)Rate);
            }

            buffer.Append(block, (long)(rendered * 1000.0 / Rate), startTicks + (long)(rendered * (double)TimeSpan.TicksPerSecond / Rate));
            rendered += Block;
        }
    }

    public static int SectionAt(double seconds)
    {
        double t = seconds % CycleSeconds;
        return t < BreakdownFrom ? 0 : t < DropAt ? 1 : 2;
    }

    private float Sample(double seconds)
    {
        double cycle = seconds % CycleSeconds;
        int section = SectionAt(seconds);
        double pad = 0.04 * (Math.Sin(2 * Math.PI * 220 * seconds) + (0.6 * Math.Sin(2 * Math.PI * 277.2 * seconds))
            + (0.5 * Math.Sin(2 * Math.PI * 329.6 * seconds)));
        if (section == 1)
        {
            return (float)pad;
        }

        double level = section == 2 ? 0.7 : 0.5;
        double beat = 60.0 / Bpm;
        double sinceBeat = cycle % beat;
        double sinceOffBeat = (cycle + (beat / 2)) % beat;
        double kick = Math.Exp(-sinceBeat * 18) * Math.Sin(2 * Math.PI * (45 + (60 * Math.Exp(-sinceBeat * 30))) * sinceBeat);
        double hat = sinceOffBeat < 0.04 ? Math.Exp(-sinceOffBeat * 110) * ((noise.NextDouble() * 2) - 1) * 0.25 : 0;
        return (float)((level * kick) + (level * hat) + pad);
    }
}
