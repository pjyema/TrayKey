// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The maths of a bar's motion: a critically damped spring, exact for any time step, that keeps its velocity when its target
/// moves, never passes where it is going, and lands.
/// </summary>
public class EasingTests
{
    private const double Frame = 1.0 / 30;       // the pace the motion was tuned at: 30 frames a second

    /// <summary>Runs the spring in equal steps for <paramref name="seconds"/> and returns where it got to.</summary>
    private static (float Value, float Velocity) Run(float value, float velocity, float target, double seconds, double step = Frame)
    {
        int steps = (int)Math.Round(seconds / step);
        for (int i = 0; i < steps; i++)
        {
            (value, velocity) = Easing.Spring(value, velocity, target, step);
        }

        return (value, velocity);
    }

    [Fact]
    public void ADecelerationHalvesTheDistanceLeftEveryHalfLife_AndStartsWithAllOfIt()
    {
        Assert.Equal(1, Easing.Decelerate(0, 0.035));
        Assert.Equal(1, Easing.Decelerate(-1, 0.035));          // a clock that stepped back is not a reason to move
        Assert.Equal(0.5, Easing.Decelerate(0.035, 0.035), 12);
        Assert.Equal(0.25, Easing.Decelerate(0.07, 0.035), 12);
        Assert.True(Easing.Decelerate(0.2, 0.035) * 24 < 0.5, "24 device pixels are within half a pixel of arriving after 0.2 s");
    }

    [Theory]
    [InlineData(0.0f, 0.0f, 1.0f)]
    [InlineData(1.0f, 0.3f, 0.0f)]
    [InlineData(0.3f, -0.5f, 0.9f)]
    public void WithNoTimePassed_NothingMoves(float value, float velocity, float target)
    {
        Assert.Equal((value, velocity), Easing.Spring(value, velocity, target, 0));
        Assert.Equal((value, velocity), Easing.Spring(value, velocity, target, -1));      // a clock that stepped back is not a reason to move
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void FromRest_ItNeverPassesItsTarget(int framesPerSecond)
    {
        foreach ((float from, float to) in new[] { (0f, 1f), (1f, 0.2f), (0.2f, 0.8f), (0.8f, 0.2f) })
        {
            float value = from;
            float velocity = 0;
            for (int i = 0; i < 2 * framesPerSecond; i++)       // two seconds of frames
            {
                (value, velocity) = Easing.Spring(value, velocity, to, 1.0 / framesPerSecond);

                Assert.InRange(value, Math.Min(from, to), Math.Max(from, to));
            }
        }
    }

    [Fact]
    public void ItTakesThePlannedTime()
    {
        // The continuous solution of a critically damped spring with a half-life of 0.12 s, in one exact step each.
        (float atSixtyThree, _) = Easing.Spring(0, 0, 1, 0.185);
        (float atNinety, _) = Easing.Spring(0, 0, 1, 0.337);

        Assert.InRange(atSixtyThree, 0.62f, 0.64f);
        Assert.InRange(atNinety, 0.89f, 0.91f);
    }

    [Fact]
    public void ItIsTheSameHoweverTheTimeIsCut()
    {
        foreach ((float from, float velocity) in new[] { (0f, 0f), (0.2f, 0.4f) })
        {
            (float once, float onceVelocity) = Easing.Spring(from, velocity, 1, 0.5);
            (float many, float manyVelocity) = Run(from, velocity, 1, 0.5, step: 0.5 / 15);

            Assert.Equal(once, many, 1e-4f);
            Assert.Equal(onceVelocity, manyVelocity, 1e-4f);
        }
    }

    [Fact]
    public void AfterASecond_ItIsInTheSameState_At30And120FramesASecond()
    {
        foreach ((float from, float velocity) in new[] { (0f, 0f), (0.2f, 0.4f), (0.9f, -0.6f) })
        {
            (float slow, float slowVelocity) = Run(from, velocity, 1, 1, step: 1.0 / 30);
            (float fast, float fastVelocity) = Run(from, velocity, 1, 1, step: 1.0 / 120);

            Assert.Equal(slow, fast, 1e-4f);
            Assert.Equal(slowVelocity, fastVelocity, 1e-4f);
        }
    }

    [Fact]
    public void ANewTarget_KeepsTheVelocity_SoTheMotionIsSmooth()
    {
        (float value, float velocity) = Run(0, 0, 1, 0.15);
        Assert.True(velocity > 1, $"it is well under way: {velocity} a second");

        (float next, float nextVelocity) = Easing.Spring(value, velocity, 0.6f, 0.001);       // the target moved

        Assert.Equal(value, next, 0.005f);                                    // the position is continuous
        Assert.True(nextVelocity > 0.9f * velocity, $"and the velocity carries over ({velocity} then {nextVelocity}), not restarting from rest");
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void ItLands_OnTheTargetWithNoVelocity(int framesPerSecond)
    {
        double frame = 1.0 / framesPerSecond;
        Assert.Equal((1f, 0f), Easing.Spring(0.9985f, 0.01f, 1f, 0.001));       // within 0.002 and slower than 0.02 a second

        float value = 0;
        float velocity = 0;
        int frames = 0;
        while (!(value == 1f && velocity == 0f) && frames < 4 * framesPerSecond)
        {
            (value, velocity) = Easing.Spring(value, velocity, 1, frame);
            frames++;
        }

        Assert.True(frames * frame <= 0.8, $"from rest toward a step it lands by 0.8 s at {framesPerSecond} frames a second: {frames} frames");
    }

    [Fact]
    public void ItDoesNotLand_WhileItIsStillMovingFast()
    {
        (float value, float velocity) = Easing.Spring(0.999f, 0.5f, 1f, 0.001);

        Assert.NotEqual((1f, 0f), (value, velocity));
    }
}
