// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Buffers.Binary;
using System.Text;
using Concentus;
using Concentus.Enums;
using Concentus.Oggfile;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace TrayKey.Tests;

/// <summary>Short audio files of every kind the tag tests need, made at test time. The MP3 and FLAC ones carry tags built here byte by byte,
/// so that the check on what a write keeps does not rest on the library that writes.</summary>
internal static class TagTestFiles
{
    private const int Rate = 44100;

    /// <summary>Stands for a cover picture: tags carry its bytes and never look inside.</summary>
    public static readonly byte[] Picture = [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, .. Noise(20_000, 3)];

    public static byte[] Noise(int length, int seed)
    {
        byte[] bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    public static string Wave(string directory, string name = "tone.wav")
    {
        string path = Path.Combine(directory, name);
        using var writer = new WaveFileWriter(path, new WaveFormat(Rate, 16, 1));
        short[] samples = Tone(Rate);
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    /// <summary>An MP3 from Windows' encoder with no tag, or with <paramref name="leading"/> in front of it.</summary>
    public static string Mp3(string directory, string name = "tone.mp3", byte[]? leading = null, byte[]? trailing = null)
    {
        byte[] encoded = File.ReadAllBytes(Encoded(directory, "plain.mp3", MediaFoundationEncoder.EncodeToMp3));
        if (encoded.AsSpan().StartsWith("ID3"u8))
        {
            int size = 10 + ((encoded[6] << 21) | (encoded[7] << 14) | (encoded[8] << 7) | encoded[9]);
            encoded = encoded[size..];
        }

        string path = Path.Combine(directory, name);
        File.WriteAllBytes(path, [.. leading ?? [], .. encoded, .. trailing ?? []]);
        File.Delete(Path.Combine(directory, "plain.mp3"));
        return path;
    }

    public static string M4a(string directory, string name = "tone.m4a")
    {
        string path = Path.Combine(directory, name);
        File.Move(Encoded(directory, "plain.m4a", MediaFoundationEncoder.EncodeToAac), path, overwrite: true);
        return path;
    }

    /// <summary>A FLAC file of uncompressed frames, with the given comments, a picture, an application block and padding.</summary>
    public static string Flac(string directory, string name = "tone.flac", params string[] comments)
    {
        short[] samples = Tone(Rate);
        using var file = new MemoryStream();
        file.Write("fLaC"u8);

        byte[] info = new byte[34];
        BinaryPrimitives.WriteUInt16BigEndian(info, 4096);
        BinaryPrimitives.WriteUInt16BigEndian(info.AsSpan(2), 4096);
        BinaryPrimitives.WriteUInt64BigEndian(info.AsSpan(10), ((ulong)Rate << 44) | (15UL << 36) | (uint)samples.Length);
        Block(file, 0, info);
        Block(file, 4, VorbisComments(comments));
        Block(file, 6, [0, 0, 0, 3, .. BigEndian(9), .. "image/png"u8, .. BigEndian(0), .. BigEndian(1), .. BigEndian(1), .. BigEndian(24),
            .. BigEndian(0), .. BigEndian(Picture.Length), .. Picture]);
        Block(file, 2, [.. "abcd"u8, .. Noise(64, 5)]);
        Block(file, 1, new byte[1024], last: true);

        for (int start = 0, number = 0; start < samples.Length; start += 4096, number++)
        {
            int count = Math.Min(4096, samples.Length - start);
            List<byte> frame = [0xFF, 0xF8, 0x79, 0x08, (byte)number, (byte)((count - 1) >> 8), (byte)(count - 1)];
            frame.Add(Crc8(frame));
            frame.Add(0x02);
            for (int i = start; i < start + count; i++)
            {
                frame.Add((byte)(samples[i] >> 8));
                frame.Add((byte)samples[i]);
            }

            ushort crc = Crc16(frame);
            frame.Add((byte)(crc >> 8));
            frame.Add((byte)crc);
            file.Write([.. frame]);
        }

        string path = Path.Combine(directory, name);
        File.WriteAllBytes(path, file.ToArray());
        return path;
    }

    public static string Opus(string directory, string name = "tone.opus")
    {
        string path = Path.Combine(directory, name);
        using var stream = File.Create(path);
        using IOpusEncoder encoder = OpusCodecFactory.CreateEncoder(48000, 1, OpusApplication.OPUS_APPLICATION_AUDIO);
        var writer = new OpusOggWriteStream(encoder, stream);
        short[] samples = Tone(48000);
        writer.WriteSamples(samples, 0, samples.Length);
        writer.Finish();
        return path;
    }

    public static string Vorbis(string directory, string name = "tone.ogg")
    {
        string path = Path.Combine(directory, name);
        File.WriteAllBytes(path, Convert.FromBase64String(OggDecodingTests.VorbisBase64));
        return path;
    }

    /// <summary>An ID3v2.3 tag of the given frames.</summary>
    public static byte[] Id3(params (string Id, byte[] Body)[] frames)
    {
        byte[] body = [.. frames.SelectMany(frame => (byte[])[.. Encoding.ASCII.GetBytes(frame.Id), .. BigEndian(frame.Body.Length), 0, 0,
            .. frame.Body])];
        int size = body.Length;
        return [.. "ID3"u8, 3, 0, 0, (byte)(size >> 21), (byte)((size >> 14) & 0x7F), (byte)((size >> 7) & 0x7F), (byte)(size & 0x7F),
            .. body];
    }

    /// <summary>A text frame's body, in Latin-1.</summary>
    public static byte[] Text(string value) => [0, .. Encoding.Latin1.GetBytes(value)];

    private static byte[] VorbisComments(string[] comments)
    {
        static byte[] Prefixed(string text) => [.. LittleEndian(Encoding.UTF8.GetByteCount(text)), .. Encoding.UTF8.GetBytes(text)];
        return [.. Prefixed("test vendor"), .. LittleEndian(comments.Length), .. comments.SelectMany(Prefixed)];
    }

    private static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    private static byte[] LittleEndian(int value) => [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];

    private static void Block(Stream file, int type, byte[] content, bool last = false)
    {
        file.Write([(byte)(type | (last ? 0x80 : 0)), (byte)(content.Length >> 16), (byte)(content.Length >> 8), (byte)content.Length]);
        file.Write(content);
    }

    private static byte Crc8(List<byte> bytes)
    {
        int crc = 0;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x80) != 0 ? ((crc << 1) ^ 0x07) & 0xFF : (crc << 1) & 0xFF;
            }
        }

        return (byte)crc;
    }

    private static ushort Crc16(List<byte> bytes)
    {
        int crc = 0;
        foreach (byte value in bytes)
        {
            crc ^= value << 8;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x8005) & 0xFFFF : (crc << 1) & 0xFFFF;
            }
        }

        return (ushort)crc;
    }

    private static short[] Tone(int rate) =>
        [.. Enumerable.Range(0, rate * 2).Select(i => (short)(8000 * Math.Sin(2 * Math.PI * 440 * i / rate)))];

    private static string Encoded(string directory, string name, Action<IWaveProvider, string, int> encode)
    {
        string wave = Wave(directory, "source.wav");
        string path = Path.Combine(directory, name);
        try
        {
            MediaFoundationApi.Startup();
            using var source = new WaveFileReader(wave);
            encode(source, path, 0);
        }
        catch (Exception exception) when (exception is not Xunit.Sdk.XunitException)
        {
            Assert.Skip($"No Media Foundation encoder here: {exception.Message}");
        }

        File.Delete(wave);
        return path;
    }
}
