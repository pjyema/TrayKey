// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.KeyDetection;

namespace TrayKey.Tray.Tests;

/// <summary>The self-test's chord step: a copy that carries the chord model must find the chords of the self-test's own music in order; one without
/// it says so and passes.</summary>
[Collection(WindowsCollection.Name)]
public class SelfTestChordTests
{
    [Fact]
    public void ACopyWithTheChordModel_FindsAmDmEAm_InOrder_OnTheSelfTestsOwnMusic()
    {
        Assert.SkipWhen(
            !ModelLocator.TryReadChordModel(out _, out _) || ModelLocator.TryCreateSKeyDetector(out _) is null,
            "The chord and key models are not fetched on this machine.");
        using var output = new StringWriter();

        int exit = SelfTest.Run(output);

        Assert.Contains("pass  chord model: heard A:min, D:min, E:maj, A:min", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, exit);
    }

    [Fact]
    public void ACopyWithoutTheChordModel_NotesItAndStillPasses()
    {
        Assert.SkipWhen(ModelLocator.TryReadChordModel(out _, out _), "This machine has the chord model: the other test covers it.");
        Assert.SkipWhen(ModelLocator.TryCreateSKeyDetector(out _) is null, "The key model is not fetched on this machine.");
        using var output = new StringWriter();

        int exit = SelfTest.Run(output);

        Assert.Contains("note  chord model: not in this copy", output.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, exit);
    }
}
