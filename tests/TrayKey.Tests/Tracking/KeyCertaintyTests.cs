// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class KeyCertaintyTests
{
    private static readonly MusicalKey AMinor = KeyNotation.Parse("A minor");

    private static KeyEstimate Estimate(double confidence, double camelotConfidence, bool settled = true) =>
        new(AMinor, confidence, camelotConfidence, settled, EvidenceSeconds: 15);

    [Theory]
    [InlineData(0.95, 0.99, KeyCertainty.Confident)]
    [InlineData(0.60, 0.65, KeyCertainty.Confident)]
    [InlineData(0.59, 0.85, KeyCertainty.FairlySure)]
    [InlineData(0.40, 0.40, KeyCertainty.FairlySure)]
    [InlineData(0.39, 0.52, KeyCertainty.ProbablyRelative)]
    [InlineData(0.20, 0.40, KeyCertainty.ProbablyRelative)]
    [InlineData(0.39, 0.39, KeyCertainty.Unsure)]
    [InlineData(0.20, 0.35, KeyCertainty.Unsure)]
    public void Of_GradesTheFusion_AtItsMeasuredThresholds(double confidence, double camelot, KeyCertainty expected)
    {
        Assert.Equal(expected, KeyCertaintyScale.Fused.Of(Estimate(confidence, camelot)));
    }

    [Theory]
    [InlineData(0.80, 0.85, KeyCertainty.Confident)]
    [InlineData(0.79, 0.85, KeyCertainty.FairlySure)]
    [InlineData(0.60, 0.60, KeyCertainty.FairlySure)]
    [InlineData(0.59, 0.72, KeyCertainty.ProbablyRelative)]
    [InlineData(0.59, 0.69, KeyCertainty.Unsure)]
    public void Of_GradesSKeyAlone_At11sThresholds(double confidence, double camelot, KeyCertainty expected)
    {
        Assert.Equal(expected, KeyCertaintyScale.SKeyAlone.Of(Estimate(confidence, camelot)));
    }

    [Fact]
    public void Of_SaysNothingOfAKeyThatHasNotSettled_HoweverSureItLooks()
    {
        Assert.Equal(KeyCertainty.Settling, KeyCertaintyScale.Fused.Of(Estimate(0.99, 0.99, settled: false)));
        Assert.Equal(KeyCertainty.Settling, KeyCertaintyScale.SKeyAlone.Of(Estimate(0.99, 0.99, settled: false)));
    }
}
