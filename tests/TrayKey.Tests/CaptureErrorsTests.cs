// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>What a failed start of a capture means to the person: for the PC's sound the one answer it always had, for the microphone a refusal,
/// no microphone, or anything else.</summary>
public class CaptureErrorsTests
{
    /// <summary>AUDCLNT_E_DEVICE_IN_USE: another program has the device in exclusive mode.</summary>
    private const int DeviceInUse = unchecked((int)0x8889000A);

    public static TheoryData<Exception, CaptureProblem> MicrophoneFailures() => new()
    {
        { new UnauthorizedAccessException(), CaptureProblem.MicrophoneBlocked },
        { new HResultException("denied", unchecked((int)0x80070005)), CaptureProblem.MicrophoneBlocked },
        { new HResultException("no device is available", unchecked((int)0x80070490)), CaptureProblem.NoMicrophone },
        { new HResultException("in use", DeviceInUse), CaptureProblem.MicrophoneUnavailable },
        { new InvalidOperationException("something else"), CaptureProblem.MicrophoneUnavailable },
        { new InvalidOperationException("wrapped", new HResultException("denied", unchecked((int)0x80070005))), CaptureProblem.MicrophoneBlocked },
        { new InvalidOperationException("wrapped", new HResultException("not found", unchecked((int)0x80070490))), CaptureProblem.NoMicrophone },
        {
            new AggregateException(new InvalidOperationException("first"), new HResultException("denied", unchecked((int)0x80070005))),
            CaptureProblem.MicrophoneBlocked
        },
        {
            new AggregateException(new InvalidOperationException("first"), new InvalidOperationException("second")),
            CaptureProblem.MicrophoneUnavailable
        },
    };

    [Theory]
    [MemberData(nameof(MicrophoneFailures))]
    public void AFailedMicrophoneStart_IsBlocked_NotThere_OrUnavailable(Exception failure, CaptureProblem expected)
    {
        Assert.Equal(expected, CaptureErrors.Classify(failure, AudioSource.Microphone));
    }

    [Theory]
    [MemberData(nameof(MicrophoneFailures))]
    public void AFailedStartOfThePcsSound_IsAlwaysNoUsableDevice_AsItWas(Exception failure, CaptureProblem microphoneAnswer)
    {
        Assert.NotEqual(CaptureProblem.None, microphoneAnswer);
        Assert.Equal(CaptureProblem.NoUsableDevice, CaptureErrors.Classify(failure, AudioSource.ThisPc));
    }

    [Fact]
    public void ARefusalAndAMissingDevice_AreWhatARetryCannotFix()
    {
        Assert.True(CaptureErrors.IsBlocked(new UnauthorizedAccessException()));
        Assert.True(CaptureErrors.IsNotFound(new HResultException("x", unchecked((int)0x80070490))));
        Assert.False(CaptureErrors.IsBlocked(new HResultException("x", DeviceInUse)));
        Assert.False(CaptureErrors.IsNotFound(new InvalidOperationException()));
    }
}
