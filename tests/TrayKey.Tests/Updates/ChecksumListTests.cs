// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

public class ChecksumListTests
{
    private const string Setup = "TrayKey-1.5.0-setup.exe";

    private static readonly string SetupHash = new('a', 64);

    private static readonly string OtherHash = new('b', 64);

    private static string Line(string hash, string name) => $"{hash}  {name}";

    [Fact]
    public void TheLineOfAFile_IsFound()
    {
        string text = Line(OtherHash, "TrayKey-1.5.0.zip") + "\n" + Line(SetupHash, Setup) + "\n";

        Assert.True(ChecksumList.TryFind(text, Setup, out string hash));
        Assert.Equal(SetupHash, hash);
    }

    [Fact]
    public void LinesEndingInCrLf_AreRead()
    {
        string text = Line(OtherHash, "TrayKey-1.5.0.zip") + "\r\n" + Line(SetupHash, Setup) + "\r\n";

        Assert.True(ChecksumList.TryFind(text, Setup, out string hash));
        Assert.Equal(SetupHash, hash);
    }

    [Fact]
    public void ALastLineWithNoLineEnd_IsRead()
    {
        Assert.True(ChecksumList.TryFind(Line(SetupHash, Setup), Setup, out string hash));
        Assert.Equal(SetupHash, hash);
    }

    [Fact]
    public void AFileListedTwice_IsRefused()
    {
        string text = Line(SetupHash, Setup) + "\n" + Line(OtherHash, Setup) + "\n";

        Assert.False(ChecksumList.TryFind(text, Setup, out string hash));
        Assert.Empty(hash);
    }

    [Fact]
    public void AnUppercaseHash_IsRefused()
    {
        Assert.False(ChecksumList.TryFind(Line(new string('A', 64), Setup), Setup, out _));
    }

    [Theory]
    [InlineData(63)]
    [InlineData(65)]
    public void AHashOfTheWrongLength_IsRefused(int length)
    {
        Assert.False(ChecksumList.TryFind(Line(new string('a', length), Setup), Setup, out _));
    }

    [Fact]
    public void AHashThatIsNotHex_IsRefused()
    {
        Assert.False(ChecksumList.TryFind(Line(new string('g', 64), Setup), Setup, out _));
    }

    [Fact]
    public void ASingleSpace_OrAStarForBinaryMode_IsRefused()
    {
        Assert.False(ChecksumList.TryFind($"{SetupHash} {Setup}", Setup, out _));
        Assert.False(ChecksumList.TryFind($"{SetupHash} *{Setup}", Setup, out _));
    }

    [Theory]
    [InlineData("TrayKey-1.5.0-setup.exe.sig")]
    [InlineData("old-TrayKey-1.5.0-setup.exe")]
    [InlineData("TrayKey-1.5.0-setup.ex")]
    public void ANameThatOnlyLooksLikeTheFile_DoesNotCount(string other)
    {
        Assert.False(ChecksumList.TryFind(Line(SetupHash, other), Setup, out _));
    }

    [Fact]
    public void ANameInTheMiddleOfALongerLine_DoesNotCount()
    {
        Assert.False(ChecksumList.TryFind($"{SetupHash}  {Setup} extra", Setup, out _));
        Assert.False(ChecksumList.TryFind($"x{SetupHash}  {Setup}", Setup, out _));
    }

    [Theory]
    [InlineData(null, Setup)]
    [InlineData("", Setup)]
    [InlineData("no sums here", Setup)]
    [InlineData("anything", null)]
    [InlineData("anything", "")]
    public void NothingToFind_IsNotFound(string? text, string? name)
    {
        Assert.False(ChecksumList.TryFind(text, name, out string hash));
        Assert.Empty(hash);
    }
}
