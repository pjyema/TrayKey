// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tray.Tests;

/// <summary>The self-test's beat step: a copy that carries the beat model must find the beats of the self-test's own click track, 120 BPM;
/// one without it says so and passes.</summary>
[Collection(WindowsCollection.Name)]
public class SelfTestBeatTests
{
    [Fact]
    public void ACopyWithTheBeatModel_FindsTheBeatOfTheSelfTestsClickTrack()
    {
        Assert.SkipWhen(ModelLocator.TryFindBeatModel(out _) is null || ModelLocator.TryCreateSKeyDetector(out _) is null,
            "The beat and key models are not fetched on this machine.");
        using var output = new StringWriter();

        int exit = SelfTest.Run(output, countSockets: () => 0);

        string text = output.ToString();
        Assert.Contains("pass  beat model: told of ", text, StringComparison.Ordinal);
        Assert.Contains("a beat every 0.50 s", text, StringComparison.Ordinal);
        Assert.Equal(0, exit);
    }

    [Fact]
    public void ACopyWithoutTheBeatModel_NotesItAndStillPasses()
    {
        Assert.SkipWhen(ModelLocator.TryFindBeatModel(out _) is not null, "This machine has the beat model: the other test covers it.");
        Assert.SkipWhen(ModelLocator.TryCreateSKeyDetector(out _) is null, "The key model is not fetched on this machine.");
        using var output = new StringWriter();

        int exit = SelfTest.Run(output, countSockets: () => 0);

        Assert.Contains("note  beat model: not in this copy", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, exit);
    }
}
