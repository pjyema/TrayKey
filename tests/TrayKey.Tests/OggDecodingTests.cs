// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using NAudio.Wave;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>Ogg Vorbis and Opus go through managed decoders, not Windows' (which may lack them), so these files must open on any
/// machine. The two fixtures are one second of a 440 Hz sine, mono, made once with ffmpeg and kept as
/// text (there is no managed Vorbis encoder to make one at run time).</summary>
public sealed class OggDecodingTests : IDisposable
{
    private const int TargetRate = 22050;
    private readonly string directory = Directory.CreateTempSubdirectory("traykey-ogg-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    public static TheoryData<string, int> Formats => new() { { "vorbis.ogg", 44100 }, { "opus.opus", 48000 } };

    private static byte[] Fixture(string name) =>
        Convert.FromBase64String(name.StartsWith("vorbis", StringComparison.Ordinal) ? VorbisBase64 : OpusBase64);

    private static bool IsBadFile(Exception? failure) =>
        failure is InvalidDataException or IOException or NotSupportedException or System.Runtime.InteropServices.COMException;

    private string Write(string name, byte[]? bytes = null)
    {
        string path = Path.Combine(directory, name);
        File.WriteAllBytes(path, bytes ?? Fixture(name));
        return path;
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Open_GivesFloatAtTheFilesOwnRateAndItsLength(string name, int rate)
    {
        using var stream = AudioFileOpener.Open(Write(name), requestFloat: true);

        Assert.Equal(rate, stream.WaveFormat.SampleRate);
        Assert.Equal(WaveFormatEncoding.IeeeFloat, stream.WaveFormat.Encoding);
        Assert.Equal(1, stream.WaveFormat.Channels);
        Assert.InRange(stream.TotalTime.TotalSeconds, 0.98, 1.02);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ReadAll_ResamplesOnceAndKeepsThePitchAndLevel(string name, int rate)
    {
        _ = rate;
        float[] samples = AudioFileMonoSource.ReadAll(Write(name), TargetRate, cancellation: TestContext.Current.CancellationToken);

        Assert.InRange(samples.Length, TargetRate - 700, TargetRate + 700);
        int crossings = 0;
        for (int i = 1; i < samples.Length; i++)
        {
            if ((samples[i - 1] < 0f) != (samples[i] < 0f))
            {
                crossings++;
            }
        }

        Assert.InRange(crossings / 2.0 * TargetRate / samples.Length, 435, 445);
        Assert.InRange(samples.Max(), 0.10f, 0.15f);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Seeking_ToTheMiddle_LeavesAboutHalfTheSong(string name, int rate)
    {
        _ = rate;
        using var stream = AudioFileOpener.Open(Write(name), requestFloat: false);
        stream.CurrentTime = TimeSpan.FromSeconds(0.5);

        byte[] block = new byte[stream.WaveFormat.AverageBytesPerSecond];
        long total = 0;
        int read;
        while ((read = stream.Read(block, 0, block.Length)) > 0)
        {
            total += read;
        }

        Assert.InRange(total / (double)stream.WaveFormat.AverageBytesPerSecond, 0.47, 0.53);
    }

    [Fact]
    public void ASurroundOpusFile_IsMixedToStereoAtItsOwnPitch()
    {
        string path = Write("surround.opus", Convert.FromBase64String(SurroundOpusBase64));

        using (var stream = AudioFileOpener.Open(path, requestFloat: true))
        {
            Assert.Equal(48000, stream.WaveFormat.SampleRate);
            Assert.Equal(2, stream.WaveFormat.Channels);
            Assert.InRange(stream.TotalTime.TotalSeconds, 0.98, 1.02);
        }

        float[] samples = AudioFileMonoSource.ReadAll(path, TargetRate, cancellation: TestContext.Current.CancellationToken);
        Assert.InRange(samples.Length, TargetRate - 700, TargetRate + 700);
        Assert.InRange(samples.Max(), 0.05f, 0.3f);
    }

    [Fact]
    public void AnOggFileIsToldByItsContent_NotItsName()
    {
        string path = Write("vorbis-with-an-opus-name.opus", Fixture("vorbis.ogg"));

        using var stream = AudioFileOpener.Open(path, requestFloat: true);

        Assert.Equal(44100, stream.WaveFormat.SampleRate);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ATruncatedFile_EndsEarlyOrFailsAsABadFile(string name, int rate)
    {
        _ = rate;
        byte[] whole = Fixture(name);
        string path = Write("cut-" + name, whole[..(whole.Length / 3)]);

        var failure = Record.Exception(() => AudioFileMonoSource.ReadAll(path, TargetRate, cancellation: TestContext.Current.CancellationToken));

        Assert.True(failure is null or InvalidDataException or IOException or EndOfStreamException, failure?.GetType().Name);
    }

    [Theory]
    [InlineData("junk.ogg")]
    [InlineData("junk.opus")]
    public void ACorruptFile_FailsAsABadFile(string name)
    {
        byte[] junk = new byte[2048];
        new Random(7).NextBytes(junk);
        string path = Write(name, junk);

        Assert.ThrowsAny<Exception>(() => AudioFileMonoSource.ReadAll(path, TargetRate, cancellation: TestContext.Current.CancellationToken));
        var failure = Record.Exception(() => AudioFileMonoSource.ReadAll(path, TargetRate, cancellation: TestContext.Current.CancellationToken));
        Assert.True(IsBadFile(failure), failure?.GetType().Name);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void AFileWithADamagedHeader_FailsAsABadFile(string name, int rate)
    {
        _ = rate;
        byte[] damaged = Fixture(name);
        for (int i = 28; i < 60; i++)
        {
            damaged[i] ^= 0x5A;
        }

        string path = Write("damaged-" + name, damaged);

        var failure = Record.Exception(() => AudioFileMonoSource.ReadAll(path, TargetRate, cancellation: TestContext.Current.CancellationToken));

        Assert.True(IsBadFile(failure), failure?.GetType().Name);
    }

    internal const string VorbisBase64 =
        "T2dnUwACAAAAAAAAAACAEIkzAAAAAKPFGhMBHgF2b3JiaXMAAAAAAUSsAAAAAAAAcBEBAAAAAAC4AU9nZ1MAAAAAAAAAAAAAgBCJMwEAAADvVJaODj7/////" +
        "//////////8RA3ZvcmJpcwwAAABMYXZmNjMuMS4xMDIBAAAAHgAAAGVuY29kZXI9TGF2YzYzLjEuMTAyIGxpYnZvcmJpcwEFdm9yYmlzIkJDVgEAQAAAJHMY" +
        "KkalcxaEEBpCUBnjHELOa+wZQkwRghwyTFvLJXOQIaSgQohbKIHQkFUAAEAAAIdBeBSEikEIIYQlPViSgyc9CCGEiDl4FIRpQQghhBBCCCGEEEIIIYRFOWiS" +
        "gydBCB2E4zA4DIPlOPgchEU5WBCDJ0HoIIQPQriag6w5CCGEJDVIUIMGOegchMIsKIqCxDC4FoQENSiMguQwyNSDC0KImoNJNfgahGdBeBaEaUEIIYQkQUiQ" +
        "gwZByBiERkFYkoMGObgUhMtBqBqEKjkIH4QgNGQVAJAAAKCiKIqiKAoQGrIKAMgAABBAURTHcRzJkRzJsRwLCA1ZBQAAAQAIAACgSIqkSI7kSJIkWZIlWZIl" +
        "WZLmiaosy7Isy7IsyzIQGrIKAEgAAFBRDEVxFAcIDVkFAGQAAAigOIqlWIqlaIrniI4IhIasAgCAAAAEAAAQNENTPEeURM9UVde2bdu2bdu2bdu2bdu2bVuW" +
        "ZRkIDVkFAEAAABDSaWapBogwAxkGQkNWAQAIAACAEYowxIDQkFUAAEAAAIAYSg6iCa0535zjoFkOmkqxOR2cSLV5kpuKuTnnnHPOyeacMc4555yinFkMmgmt" +
        "OeecxKBZCpoJrTnnnCexedCaKq0555xxzulgnBHGOeecJq15kJqNtTnnnAWtaY6aS7E555xIuXlSm0u1Oeecc84555xzzjnnnOrF6RycE84555yovbmWm9DF" +
        "OeecT8bp3pwQzjnnnHPOOeecc84555wgNGQVAAAEAEAQho1h3CkI0udoIEYRYhoy6UH36DAJGoOcQurR6GiklDoIJZVxUkonCA1ZBQAAAgBACCGFFFJIIYUU" +
        "UkghhRRiiCGGGHLKKaeggkoqqaiijDLLLLPMMssss8w67KyzDjsMMcQQQyutxFJTbTXWWGvuOeeag7RWWmuttVJKKaWUUgpCQ1YBACAAAARCBhlkkFFIIYUU" +
        "Yogpp5xyCiqogNCQVQAAIACAAAAAAE/yHNERHdERHdERHdERHdHxHM8RJVESJVESLdMyNdNTRVV1ZdeWdVm3fVvYhV33fd33fd34dWFYlmVZlmVZlmVZlmVZ" +
        "lmVZliA0ZBUAAAIAACCEEEJIIYUUUkgpxhhzzDnoJJQQCA1ZBQAAAgAIAAAAcBRHcRzJkRxJsiRL0iTN0ixP8zRPEz1RFEXTNFXRFV1RN21RNmXTNV1TNl1V" +
        "Vm1Xlm1btnXbl2Xb933f933f933f933f931dB0JDVgEAEgAAOpIjKZIiKZLjOI4kSUBoyCoAQAYAQAAAiuIojuM4kiRJkiVpkmd5lqiZmumZniqqQGjIKgAA" +
        "EABAAAAAAAAAiqZ4iql4iqh4juiIkmiZlqipmivKpuy6ruu6ruu6ruu6ruu6ruu6ruu6ruu6ruu6ruu6ruu6ruu6rguEhqwCACQAAHQkR3IkR1IkRVIkR3KA" +
        "0JBVAIAMAIAAABzDMSRFcizL0jRP8zRPEz3REz3TU0VXdIHQkFUAACAAgAAAAAAAAAzJsBTL0RxNEiXVUi1VUy3VUkXVU1VVVVVVVVVVVVVVVVVVVVVVVVVV" +
        "VVVVVVVVVVVVVVVVVU3TNE0TCA1ZCQAAAQDAHITOLaiQSQktmIooxCToUkEHKejOMIKg9xI5g5zHFDlCkMaWSYSYBkJDVgQAUQAAgDHIMcQccs5R6iRFzjkq" +
        "HaXGOUepo9RRSrGmGDNKJbZUa+Oco9RR6iilGkuLHaUUY4qxAACAAAcAgAALodCQFQFAFAAAgRBSCimFlGLOKeeQUsox5hxSijmnnFPOOSidlMo5Jp2TEiml" +
        "nGPOKeeclM5J5ZyT0kkoAAAgwAEAIMBCKDRkRQAQJwDgcBzNkzRNFCVNE0VPFF3VE0XVlTTNNDVRVFVNFE3VVFVZFk3VlSVNM01NFFVTE0VVFVVTlk1VlWXP" +
        "NG3ZVFXdFlVVt2Vb9m1XlnXfM03ZFlXV1k1VtXVXlnXdlW3dlzTNNDVRVFVNFFXXVFVbNlXVtjVRdF1RVWVZVFVZdmXXtlVX1nVNFF3XU03ZFVVVllXZ1WVV" +
        "lnVfdFVdV13X11VX9n3Z1n1d1nVhGFXV1k3X1XVVdnVf1m3fl3VdWCZNM01NFF1VE0VVNVXVtk1VlW1NFF1XVFVZFk3VlVXZ9XXVdW1dE0XXFVVVlkVVlV1V" +
        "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" +
        "2ARQFAA=";

    private const string OpusBase64 =
        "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" +
        "l+mMlbCpGP7lkKw=";

    private const string SurroundOpusBase64 =
        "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" +
        "FSI/csCsmP/+";
}
