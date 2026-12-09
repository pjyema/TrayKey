// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Buffers.Binary;
using System.Text;
using TrayKey.Cli;

namespace TrayKey.Tests;

/// <summary><c>--labels tags</c> on FLAC: the Vorbis comment block, built here byte by byte (no audio file is committed).</summary>
public sealed class FlacTagsTests
{
    /// <summary>"fLaC", a STREAMINFO block of zeros, then a Vorbis comment block with these entries, marked last.</summary>
    private static MemoryStream Flac(params string[] comments)
    {
        var stream = new MemoryStream();
        stream.Write("fLaC"u8);

        stream.Write([0x00, 0x00, 0x00, 34]);
        stream.Write(new byte[34]);

        var block = new MemoryStream();
        void WriteInt(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            block.Write(bytes);
        }

        void WriteString(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            WriteInt(bytes.Length);
            block.Write(bytes);
        }

        WriteString("reference libFLAC 1.4.3");
        WriteInt(comments.Length);
        foreach (string comment in comments)
        {
            WriteString(comment);
        }

        int length = (int)block.Length;
        stream.Write([0x84, (byte)(length >> 16), (byte)(length >> 8), (byte)length]);
        stream.Write(block.ToArray());
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void TheInitialKeyComment_IsRead()
    {
        using MemoryStream flac = Flac("TITLE=Something", "INITIALKEY=8A", "ARTIST=Someone");
        Assert.Equal("8A", FlacTags.InitialKey(flac));
    }

    [Fact]
    public void InitialKey_WinsOverKey_WhateverTheCaseOrOrder()
    {
        using MemoryStream flac = Flac("key=C", "initialkey= Am ");
        Assert.Equal("Am", FlacTags.InitialKey(flac));
    }

    [Fact]
    public void KeyAlone_IsUsed()
    {
        using MemoryStream flac = Flac("KEY=F#m");
        Assert.Equal("F#m", FlacTags.InitialKey(flac));
    }

    [Fact]
    public void NoKeyComment_OrNotFlac_GivesNull()
    {
        using MemoryStream untagged = Flac("TITLE=Something");
        using var notFlac = new MemoryStream("ID3\u0003"u8.ToArray());

        Assert.Null(FlacTags.InitialKey(untagged));
        Assert.Null(FlacTags.InitialKey(notFlac));
    }

    [Fact]
    public void ATruncatedBlock_GivesNull_NotAnException()
    {
        using MemoryStream whole = Flac("INITIALKEY=8A");
        using var cut = new MemoryStream(whole.ToArray()[..^6]);

        Assert.Null(FlacTags.InitialKey(cut));
    }
}
