// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>The microphone starts raw when it can, and once more without raw after a failure that is not a refusal or a missing device.</summary>
public class MicrophoneStartTests
{
    private static readonly HResultException Denied = new("denied", unchecked((int)0x80070005));
    private static readonly HResultException Missing = new("no device", unchecked((int)0x80070490));

    [Fact]
    public void WithRawSupported_RawIsTriedFirst_AndKept()
    {
        var calls = new List<bool>();

        (string started, bool raw) = MicrophoneStart.Run(rawSupported: true, wantRaw =>
        {
            calls.Add(wantRaw);
            return "raw recorder";
        });

        Assert.Equal([true], calls);
        Assert.True(raw);
        Assert.Equal("raw recorder", started);
    }

    [Fact]
    public void WithRawNotSupported_RawIsNeverAskedFor()
    {
        var calls = new List<bool>();

        (_, bool raw) = MicrophoneStart.Run(rawSupported: false, wantRaw =>
        {
            calls.Add(wantRaw);
            return "windows recorder";
        });

        Assert.Equal([false], calls);
        Assert.False(raw);
    }

    [Fact]
    public void ARawStartThatFailsForAnyOtherReason_IsFollowedByOneStartWithoutRaw()
    {
        var calls = new List<bool>();

        (string started, bool raw) = MicrophoneStart.Run(rawSupported: true, wantRaw =>
        {
            calls.Add(wantRaw);
            return wantRaw ? throw new InvalidOperationException("raw is not supported after all") : "windows recorder";
        });

        Assert.Equal([true, false], calls);
        Assert.False(raw);
        Assert.Equal("windows recorder", started);
    }

    [Theory]
    [InlineData("denied")]
    [InlineData("missing")]
    public void ARefusalOrAMissingDevice_IsThrownAtOnce_WithoutASecondStart(string which)
    {
        var calls = new List<bool>();
        HResultException failure = which == "denied" ? Denied : Missing;

        HResultException thrown = Assert.Throws<HResultException>(() => MicrophoneStart.Run<string>(rawSupported: true, wantRaw =>
        {
            calls.Add(wantRaw);
            throw failure;
        }));

        Assert.Same(failure, thrown);
        Assert.Equal([true], calls);
    }

    [Fact]
    public void WhenTheSecondStartFailsToo_ItsFailureIsThrown()
    {
        var calls = new List<bool>();

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => MicrophoneStart.Run<string>(rawSupported: true, wantRaw =>
        {
            calls.Add(wantRaw);
            throw new InvalidOperationException(wantRaw ? "first" : "second");
        }));

        Assert.Equal("second", thrown.Message);
        Assert.Equal([true, false], calls);
    }

    [Fact]
    public void AStartWithoutRawThatFails_IsThrown_AndNotRetried()
    {
        var calls = new List<bool>();

        Assert.Throws<InvalidOperationException>(() => MicrophoneStart.Run<string>(rawSupported: false, wantRaw =>
        {
            calls.Add(wantRaw);
            throw new InvalidOperationException("no");
        }));

        Assert.Equal([false], calls);
    }
}
