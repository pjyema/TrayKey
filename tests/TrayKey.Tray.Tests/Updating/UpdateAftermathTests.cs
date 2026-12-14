// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>An update the app started and quit for is judged by the version that runs next.</summary>
public sealed class UpdateAftermathTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void WithNothingPending_ThereIsNoAftermath(string? pending) =>
        Assert.Null(UpdateAftermath.Of(pending, "1.0.0"));

    [Theory]
    [InlineData("1.5.0", "1.5.0")]
    [InlineData("1.5.0", "1.5.0+abc123")]
    [InlineData("1.5.0-beta.2", "1.5.0-beta.2")]
    public void TheVersionThatWasWanted_IsInstalled(string pending, string running)
    {
        UpdateAftermath? aftermath = UpdateAftermath.Of(pending, running);

        Assert.NotNull(aftermath);
        Assert.True(aftermath.Installed);
        Assert.Equal(pending, aftermath.Version);
    }

    [Theory]
    [InlineData("1.5.0", "1.0.1")]
    [InlineData("1.5.0", "1.5.0-beta.2")]
    [InlineData("1.5.0-beta.2", "1.5.0-beta.1")]
    public void AnotherVersion_IsNotInstalled(string pending, string running)
    {
        UpdateAftermath? aftermath = UpdateAftermath.Of(pending, running);

        Assert.NotNull(aftermath);
        Assert.False(aftermath.Installed);
        Assert.Equal(pending, aftermath.Version);
    }

    [Fact]
    public void TextThatIsNotAVersion_IsComparedAsText()
    {
        Assert.True(UpdateAftermath.Of("nightly", "nightly")!.Installed);
        Assert.False(UpdateAftermath.Of("nightly", "1.0.0")!.Installed);
    }
}
