// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace TrayKey.Tests;

/// <summary>The installer's pictures, read from the script and the files as text and bytes: every picture the script names is there, the right
/// shape, and has its dark twin (Setup's dark wizard shows Inno Setup's own stock art for any picture that has none), and the style can be
/// forced to light or dark so both can be looked at without changing the machine.</summary>
public partial class InstallerArtTests
{
    private static string Root()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }

    private static string Directive(string name)
    {
        Match line = Regex.Match(File.ReadAllText(Path.Combine(Root(), "installer", "TrayKey.iss")), $@"^{name}=(.+)$", RegexOptions.Multiline);
        Assert.True(line.Success, $"{name} is not set");
        return line.Groups[1].Value.Trim();
    }

    /// <summary>The files a directive names, with the script's picture-theme define read as its default, the light pictures.</summary>
    private static string[] Files(string directive, string theme = "light") =>
        [.. Directive(directive).Split(',').Select(file => file.Trim().Replace("{#PictureTheme}", theme, StringComparison.Ordinal))];

    private static string PathOf(string file) => Path.Combine(Root(), "installer", file.Replace('\\', Path.DirectorySeparatorChar));

    /// <summary>A PNG's size, from its header: the signature, then the IHDR chunk's width and height.</summary>
    private static (int Width, int Height) SizeOf(string path)
    {
        byte[] header = new byte[24];
        using (FileStream stream = File.OpenRead(path))
        {
            Assert.Equal(header.Length, stream.Read(header, 0, header.Length));
        }

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, header[..4]);
        return (BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20)));
    }

    private static readonly string[] Directives =
        ["WizardImageFile", "WizardImageFileDynamicDark", "WizardSmallImageFile", "WizardSmallImageFileDynamicDark"];

    [Fact]
    public void EveryPictureTheScriptNamesExists_InAFileOfItsOwn_ForFourDisplayScales()
    {
        foreach (string directive in Directives)
        {
            // Both ways the define can come out name real files: a build forced to dark uses the dark pictures as its main ones.
            Assert.All(Files(directive, "dark"), file => Assert.True(File.Exists(PathOf(file)), $"{directive}: {file} is missing"));
            string[] files = Files(directive);
            Assert.Equal(4, files.Length);
            Assert.All(files, file =>
            {
                Assert.StartsWith(@"art\", file, StringComparison.Ordinal);
                Assert.True(File.Exists(PathOf(file)), $"{directive}: {file} is missing");
            });
            Assert.Equal(files.Length, files.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    [Fact]
    public void TheLargePicturesHaveTheWizardsShape_AndGrowWithTheScale()
    {
        foreach (string directive in new[] { "WizardImageFile", "WizardImageFileDynamicDark" })
        {
            (int Width, int Height)[] sizes = [.. Files(directive).Select(file => SizeOf(PathOf(file)))];
            Assert.All(sizes, size => Assert.InRange((double)size.Width / size.Height, (164.0 / 314) * 0.99, (164.0 / 314) * 1.01));
            Assert.Equal(sizes.OrderBy(size => size.Width), sizes);
            Assert.Equal(sizes.Length, sizes.Select(size => size.Width).Distinct().Count());
        }
    }

    [Fact]
    public void TheSmallPicturesAreSquare_AndGrowWithTheScale()
    {
        foreach (string directive in new[] { "WizardSmallImageFile", "WizardSmallImageFileDynamicDark" })
        {
            (int Width, int Height)[] sizes = [.. Files(directive).Select(file => SizeOf(PathOf(file)))];
            Assert.All(sizes, size => Assert.Equal(size.Width, size.Height));
            Assert.Equal(sizes.OrderBy(size => size.Width), sizes);
            Assert.Equal(sizes.Length, sizes.Select(size => size.Width).Distinct().Count());
        }
    }

    [Fact]
    public void TheDarkWizardHasItsOwnLargePictures_NotTheLightOnes()
    {
        Assert.Empty(Files("WizardImageFile").Intersect(Files("WizardImageFileDynamicDark"), StringComparer.OrdinalIgnoreCase));
        Assert.All(Files("WizardImageFileDynamicDark"), file => Assert.Contains("-dark", file, StringComparison.Ordinal));
        Assert.All(Files("WizardImageFile"), file => Assert.Contains("-light", file, StringComparison.Ordinal));
    }

    [Fact]
    public void TheStyleCanBeForcedToLightOrDark_ByADefineThatDefaultsToFollowingWindows()
    {
        Assert.Equal("modern {#WizardMode}", Directive("WizardStyle"));
        string script = File.ReadAllText(Path.Combine(Root(), "installer", "TrayKey.iss"));
        Assert.Matches(@"#ifndef WizardMode\s+#define WizardMode ""dynamic""\s+#endif", script);
        Assert.Matches(@"#if WizardMode == ""dark""\s+#define PictureTheme ""dark""\s+#else\s+#define PictureTheme ""light""\s+#endif", script);
    }

    [Fact]
    public void TheWelcomePageIsShown_BecauseItCarriesTheLargePicture()
    {
        Assert.Equal("no", Directive("DisableWelcomePage"));
    }

    [Fact]
    public void TheArtIsSmallEnoughToCarryInEveryInstaller()
    {
        long total = Directory.EnumerateFiles(Path.Combine(Root(), "installer", "art"), "*.png").Sum(file => new FileInfo(file).Length);
        Assert.InRange(total, 1, 400 * 1024);
    }
}
