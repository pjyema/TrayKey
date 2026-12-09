// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tools;

/// <summary>Tells what a window's opening looked like from pictures of the screen taken while it opened: which of them show something that
/// belongs to neither the screen before nor the finished window. A pixel passes when it lies, to within <see cref="Tolerance"/> levels of its
/// largest colour channel, on the line between what was there before and what the finished window has at that place or a few pixels higher
/// (a window that rises into its place is shown that many pixels lower on the way), so a fade or a rise is not an artefact; a white patch,
/// a control that is not yet painted and a window that is the wrong size are.</summary>
internal static class OpeningAnalysis
{
    /// <summary>How far, in levels of the largest colour channel, a pixel may be from the line between the screen before and the finished
    /// window.</summary>
    internal const int Tolerance = 24;

    /// <summary>The share of a picture's pixels that may be foreign before the picture is: a few anti-aliased pixels move by a pixel in a
    /// rise.</summary>
    internal const double ForeignShare = 0.002;

    /// <summary>The share of pixels of <paramref name="frame"/> that belong to neither <paramref name="before"/> nor <paramref name="final"/> shifted
    /// down by 0 to <paramref name="maxShift"/> pixels (or any blend of the two).</summary>
    public static double ForeignShareOf(Pixels before, Pixels frame, Pixels final, int maxShift)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(final);
        int width = frame.Width;
        int height = frame.Height;
        ArgumentOutOfRangeException.ThrowIfNotEqual(before.Data.Length, frame.Data.Length);
        ArgumentOutOfRangeException.ThrowIfNotEqual(final.Data.Length, frame.Data.Length);

        long foreign = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (y * width) + x;
                if (Between(frame.Data[at], before.Data[at], final.Data[at]))
                {
                    continue;
                }

                bool explained = false;
                for (int shift = 1; shift <= maxShift && !explained; shift++)
                {
                    int from = (Math.Max(y - shift, 0) * width) + x;
                    explained = Between(frame.Data[at], before.Data[at], final.Data[from]);
                }

                if (!explained)
                {
                    foreign++;
                }
            }
        }

        return (double)foreign / Math.Max(1, (long)width * height);
    }

    /// <summary>Whether <paramref name="frame"/> is the finished window: no more than <see cref="ForeignShare"/> of its pixels is more than
    /// <see cref="Tolerance"/> levels from <paramref name="final"/>.</summary>
    public static bool IsWhole(Pixels frame, Pixels final)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(final);
        long different = 0;
        for (int at = 0; at < frame.Data.Length; at++)
        {
            different += Distance(frame.Data[at], final.Data[at]) > Tolerance ? 1 : 0;
        }

        return (double)different / Math.Max(1, frame.Data.Length) <= ForeignShare;
    }

    /// <summary>Whether <paramref name="colour"/> lies within <see cref="Tolerance"/> of the line from <paramref name="from"/> to
    /// <paramref name="to"/>, in the largest colour channel's difference.</summary>
    private static bool Between(int colour, int from, int to)
    {
        int red = (colour >> 16) & 0xFF;
        int green = (colour >> 8) & 0xFF;
        int blue = colour & 0xFF;
        int fromRed = (from >> 16) & 0xFF;
        int fromGreen = (from >> 8) & 0xFF;
        int fromBlue = from & 0xFF;
        int stepRed = ((to >> 16) & 0xFF) - fromRed;
        int stepGreen = ((to >> 8) & 0xFF) - fromGreen;
        int stepBlue = (to & 0xFF) - fromBlue;
        int length = (stepRed * stepRed) + (stepGreen * stepGreen) + (stepBlue * stepBlue);
        double along = length == 0
            ? 0
            : Math.Clamp((((red - fromRed) * stepRed) + ((green - fromGreen) * stepGreen) + ((blue - fromBlue) * stepBlue)) / (double)length, 0, 1);
        double worst = Math.Max(
            Math.Abs(red - (fromRed + (along * stepRed))),
            Math.Max(Math.Abs(green - (fromGreen + (along * stepGreen))), Math.Abs(blue - (fromBlue + (along * stepBlue)))));
        return worst <= Tolerance;
    }

    private static int Distance(int one, int other) =>
        Math.Max(
            Math.Abs(((one >> 16) & 0xFF) - ((other >> 16) & 0xFF)),
            Math.Max(Math.Abs(((one >> 8) & 0xFF) - ((other >> 8) & 0xFF)), Math.Abs((one & 0xFF) - (other & 0xFF))));
}
