// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Animation;

/// <summary>The maths of motion, kept apart from any control so that it can be tested with numbers alone.</summary>
internal static class Easing
{
    /// <summary>The half-life of a note bar's spring, in seconds: short enough that a chord change is seen at once, long enough that the bars glide
    /// instead of jumping.</summary>
    internal const double NotesHalfLife = 0.12;

    /// <summary>Within this of its target, and slower than <see cref="SettledSpeed"/>, a value has landed: the last sliver of a spring is
    /// never worth a frame.</summary>
    internal const double Settled = 0.002;

    /// <summary>The speed, per second, below which a value that is within <see cref="Settled"/> of its target stops.</summary>
    internal const double SettledSpeed = 0.02;

    /// <summary>How much of a distance is left <paramref name="seconds"/> after a movement began, when it halves every <paramref name="halfLife"/>:
    /// 1 at the start, then falling fast and ever more gently, as a flyout comes to rest. A closed form of the time since the start, so the
    /// display's rate changes how smooth the movement is and nothing else.</summary>
    internal static double Decelerate(double seconds, double halfLife) => seconds <= 0 ? 1 : Math.Pow(2, -seconds / halfLife);

    /// <summary>Moves a value toward <paramref name="target"/> for <paramref name="seconds"/> on a critically damped spring (Daniel Holden,
    /// "Spring-It-On", the exact solution): it glides there and never passes it from rest, rising and falling at one pace. Solved exactly,
    /// so the answer is the same however the time was cut into frames. The velocity is part of the state and carries over when the target
    /// moves, so a run of new targets is one smooth glide where a first-order ease would restart from full speed and kick. With no time
    /// passed nothing moves, and within
    /// <see cref="Settled"/> of the target and slower than <see cref="SettledSpeed"/> it lands exactly. <paramref name="halfLife"/> is the
    /// time in which the gap halves from rest.</summary>
    internal static (float Value, float Velocity) Spring(float value, float velocity, float target, double seconds, double halfLife = NotesHalfLife)
    {
        if (seconds <= 0)
        {
            return (value, velocity);
        }

        double y = 2 * Math.Log(2) / halfLife;          // half the damping
        double gap = value - target;
        double carried = velocity + (gap * y);
        double decay = Math.Exp(-y * seconds);
        double next = target + (decay * (gap + (carried * seconds)));
        double nextVelocity = decay * (velocity - (carried * y * seconds));

        return Math.Abs(next - target) <= Settled && Math.Abs(nextVelocity) <= SettledSpeed
            ? (target, 0)
            : ((float)next, (float)nextVelocity);
    }
}
