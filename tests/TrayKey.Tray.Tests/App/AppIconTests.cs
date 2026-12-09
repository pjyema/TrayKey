// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The window icon is the embedded icon file with every size in it, so a title bar can use the hand-drawn small ones.</summary>
public class AppIconTests
{
    private static readonly int[] ExpectedSizes = [16, 20, 24, 32, 40, 48, 64, 256];

    [Fact]
    public void Load_carries_every_size_of_the_icon_file()
    {
        using Stream? stream = typeof(AppIcon).Assembly.GetManifestResourceStream(AppIcon.ResourceName);
        Assert.NotNull(stream);

        using var reader = new BinaryReader(stream);
        Assert.Equal(0, reader.ReadUInt16());
        Assert.Equal(1, reader.ReadUInt16());
        int count = reader.ReadUInt16();

        var sizes = new List<int>();
        for (int i = 0; i < count; i++)
        {
            byte width = reader.ReadByte();
            reader.ReadBytes(15);
            sizes.Add(width == 0 ? 256 : width);
        }

        Assert.Equal(ExpectedSizes, sizes.Order().ToArray());
    }

    [Fact]
    public void Load_returns_an_icon()
    {
        using Icon? icon = AppIcon.Load();

        Assert.NotNull(icon);
    }
}
