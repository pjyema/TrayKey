// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The type ramp's roles that are more than a size.</summary>
public class TypefaceTests
{
    [Fact]
    public void BodyStrong_IsTheSemiboldAtBodySize()
    {
        using Font font = Typeface.BodyStrong();

        Assert.Equal(Typeface.Body, font.SizeInPoints);
        Assert.Equal(Typeface.TextSemibold, font.Name);
        Assert.Contains("Semibold", font.Name);
    }

    [Fact]
    public void Semibold_IsOneOfTheTwoFamiliesTheRampNames()
    {
        Assert.True(Typeface.TextSemibold is "Segoe UI Variable Text Semibold" or "Segoe UI Semibold", Typeface.TextSemibold);
    }
}
