// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class SemanticVersionTests
{
    private static SemanticVersion V(string text)
    {
        Assert.True(SemanticVersion.TryParse(text, out SemanticVersion? version), text);
        return version;
    }

    // Each line is older than the next: semver.org's own example of precedence, then the numbered betas of a later version.
    [Fact]
    public void Precedence_FollowsTheStandard()
    {
        string[] ascending =
        [
            "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0",
            "1.1.0-beta.9", "1.1.0-beta.12", "1.1.0-beta.13", "1.1.0", "1.1.1", "1.10.0", "2.0.0",
        ];

        for (int i = 0; i < ascending.Length; i++)
        {
            for (int j = 0; j < ascending.Length; j++)
            {
                Assert.Equal(Math.Sign(i.CompareTo(j)), Math.Sign(SemanticVersion.Compare(V(ascending[i]), V(ascending[j]))));
            }
        }
    }

    [Fact]
    public void ABetaIsOlderThanItsRelease_AndANumberedBetaIsComparedAsANumber()
    {
        Assert.True(V("1.1.0").IsNewerThan(V("1.1.0-beta.12")));
        Assert.True(V("1.1.0-beta.12").IsNewerThan(V("1.1.0-beta.9")));
        Assert.False(V("1.1.0-beta.9").IsNewerThan(V("1.1.0-beta.12")));
    }

    [Fact]
    public void BuildMetadataIsIgnored()
    {
        Assert.Equal(V("1.1.0-beta.12"), V("1.1.0-beta.12+4e79bd8a1c2f"));
        Assert.False(V("1.1.0+b").IsNewerThan(V("1.1.0+a")));
        Assert.Equal("1.1.0-beta.12", V("1.1.0-beta.12+4e79bd8a1c2f").ToString());
    }

    [Theory]
    [InlineData("1.1.0", false)]
    [InlineData("1.1.0-beta.12", true)]
    public void IsPrerelease_SaysWhetherThereIsAPrereleasePart(string text, bool expected) => Assert.Equal(expected, V(text).IsPrerelease);

    [Theory]
    [InlineData("")]
    [InlineData("v1.1.0")]
    [InlineData("1.1")]
    [InlineData("1.1.0.1")]
    [InlineData("01.1.0")]
    [InlineData("1.1.0-")]
    [InlineData("1.1.0-beta..1")]
    [InlineData("1.1.0-01")]
    [InlineData("1.1.0 ")]
    [InlineData("one.two.three")]
    [InlineData("99999999999999999999.0.0")]
    [InlineData("unknown")]
    public void TextThatIsNotAVersion_IsRefused(string text) => Assert.False(SemanticVersion.TryParse(text, out _));

    [Fact]
    public void NullAndTooLongTextAreRefused()
    {
        Assert.False(SemanticVersion.TryParse(null, out _));
        Assert.False(SemanticVersion.TryParse("1.0.0-" + new string('a', 100), out _));
    }
}
