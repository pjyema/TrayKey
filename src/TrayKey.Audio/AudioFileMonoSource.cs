// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.Versioning;
using NAudio.Wave;

namespace TrayKey.Audio;

/// <summary>Reads an audio file as mono audio at the analysis sample rate, through the same <see cref="MonoResampler"/> the live capture path uses,
/// so the analysis chain can be debugged with reproducible input and no audio device (and tested in CI): if live and file results disagree
/// for the same audio, the bug is in capture. WAV is read directly, everything else (MP3, AAC/M4A, FLAC, WMA) through Windows Media
/// Foundation, whose codecs ship with Windows; Ogg Vorbis and Opus, which Windows does not reliably ship, by managed decoders
/// (<see cref="AudioFileOpener"/>).</summary>
public static class AudioFileMonoSource
{
    public static readonly IReadOnlySet<string> SupportedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".wav", ".mp3", ".m4a", ".aac", ".mp4", ".flac", ".wma", ".aiff", ".aif", ".ogg", ".opus",
        };

    /// <summary>Reads the whole file. With <paramref name="maxSeconds"/> it stops decoding once the result is longer than that (one block
    /// past it, so a caller that checks the length still sees "too long" without the rest of a long mix being decoded), and
    /// <paramref name="cancellation"/> ends the read between blocks.</summary>
    [SupportedOSPlatform("windows6.1")]
    public static float[] ReadAll(string path, int targetSampleRate, double? maxSeconds = null, CancellationToken cancellation = default)
    {
        if (string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase))
        {
            using var wave = new WaveFileReader(path);
            return ReadAll(wave, targetSampleRate, maxSeconds, cancellation);
        }

        // Float is asked for so the decoder does not quantise to 16 bits on our behalf. It is a request,
        // not a guarantee; MonoResampler copes with whichever format comes back.
        using var reader = AudioFileOpener.Open(path, requestFloat: true);
        return ReadAll(reader, targetSampleRate, maxSeconds, cancellation);
    }

    public static float[] ReadAll(
        WaveStream reader, int targetSampleRate, double? maxSeconds = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var resampler = new MonoResampler(reader.WaveFormat, targetSampleRate);

        // Length is only an estimate for compressed formats, so it sizes the list, never the loop.
        long estimatedFrames = reader.Length / Math.Max(1, reader.WaveFormat.BlockAlign);
        double ratio = (double)targetSampleRate / reader.WaveFormat.SampleRate;
        var output = new List<float>(capacity: (int)Math.Min(int.MaxValue / 2, (estimatedFrames * ratio) + 1024));

        // Roughly a quarter second per read, rounded to whole frames so no frame is ever split
        // across two calls - a split frame would desynchronise the channel interleave.
        int blockSize = reader.WaveFormat.BlockAlign * Math.Max(1, reader.WaveFormat.SampleRate / 4);
        byte[] block = new byte[blockSize];
        int carried = 0;

        long maxSamples = maxSeconds is { } limit ? (long)(limit * targetSampleRate) : long.MaxValue;
        while (output.Count <= maxSamples)
        {
            cancellation.ThrowIfCancellationRequested();
            int read = reader.Read(block, carried, block.Length - carried);
            if (read == 0)
            {
                break;
            }

            // A decoder may hand back a partial frame; keep the remainder for the next call rather
            // than dropping it, or every later frame would be misaligned.
            int available = carried + read;
            int whole = available - (available % reader.WaveFormat.BlockAlign);
            output.AddRange(resampler.Process(block.AsSpan(0, whole)));

            carried = available - whole;
            block.AsSpan(whole, carried).CopyTo(block);
        }

        return [.. output];
    }
}
