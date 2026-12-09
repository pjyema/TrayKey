// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace TrayKey.Evaluation;

/// <summary>Wraps a key detector and remembers, on disk, what it said about each window of audio, so that a
/// sweep over smoothing settings (memory, margin, hold) pays for the detector once instead of once
/// per setting.</summary>
/// <remarks>
/// A window is identified by a hash of its samples, so a hit is exact, "no reading" included, while the detector behaves as it did: the
/// file is named for
/// <see cref="IKeyDetector.Identity"/>, which covers the model weights, but a change to a detector's own code needs a fresh directory. The
/// file is append-only, written as each answer is computed and held open for the detector's lifetime, so two runs cannot share a
/// directory. Parallel workers (<c>--jobs</c>) each write a file of their own (<c>.w1</c>, <c>.w2</c> ...) and each reads every sibling's
/// when it opens. Not thread-safe, and it does not dispose the detector it wraps.
/// </remarks>
public sealed class CachingKeyDetector : IKeyDetector
{
    // One record: a 128-bit prefix of the window's SHA-256, a flag for "no reading", then 24 scores.
    private const int IdBytes = 16;
    private const int RecordBytes = IdBytes + 1 + (MusicalKey.Count * sizeof(float));

    private readonly IKeyDetector inner;
    private readonly FileStream file;
    private readonly Dictionary<Guid, KeyScores?> known = [];

    public CachingKeyDetector(IKeyDetector inner, string directory, int worker = 0)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegative(worker);
        this.inner = inner;

        Directory.CreateDirectory(directory);
        string stem = FileStem(inner.Identity);
        string path = Path.Combine(directory, worker == 0 ? $"{stem}.readings" : $"{stem}.w{worker}.readings");

        // Unbuffered, so a killed run loses at most the record it was writing. Others may read it (a sibling worker
        // loading at start) but not write it, which is what keeps a second run out.
        try
        {
            file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, bufferSize: 1);
        }
        catch (IOException exception) when (File.Exists(path))
        {
            throw new IOException(
                $"The readings cache '{path}' is in use by another run. A cache belongs to one run at a time: " +
                "give each parallel run its own copy of the directory.",
                exception);
        }

        Load();
        LoadSiblings(directory, stem, path);
    }

    public string Name => inner.Name;

    public string Identity => inner.Identity;

    public int RequiredSampleRate => inner.RequiredSampleRate;

    public int MinimumSampleCount => inner.MinimumSampleCount;

    /// <summary>Windows answered from the file.</summary>
    public int Hits { get; private set; }

    /// <summary>Windows the wrapped detector had to analyse.</summary>
    public int Misses { get; private set; }

    /// <summary>Windows the file held when this detector opened it.</summary>
    public int Loaded { get; private set; }

    public bool TryAnalyze(ReadOnlySpan<float> monoSamples, out KeyScores? scores)
    {
        Guid id = Identify(monoSamples);
        if (known.TryGetValue(id, out scores))
        {
            Hits++;
            return scores is not null;
        }

        scores = inner.TryAnalyze(monoSamples, out KeyScores? computed) ? computed : null;
        Remember(id, scores);
        Misses++;
        return scores is not null;
    }

    public void Dispose() => file.Dispose();

    private static Guid Identify(ReadOnlySpan<float> samples)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(MemoryMarshal.AsBytes(samples), hash);
        return new Guid(hash[..IdBytes]);
    }

    private static string FileStem(string identity)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return string.Concat(identity.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c));
    }

    private void Load()
    {
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);

        int whole = bytes.Length / RecordBytes;
        for (int i = 0; i < whole; i++)
        {
            ReadOnlySpan<byte> record = bytes.AsSpan(i * RecordBytes, RecordBytes);
            known[new Guid(record[..IdBytes])] = record[IdBytes] == 0
                ? null
                : new KeyScores(MemoryMarshal.Cast<byte, float>(record[(IdBytes + 1)..]).ToArray());
        }

        // A torn last record - the run was killed mid-write - is dropped, so new ones stay aligned.
        file.SetLength((long)whole * RecordBytes);
        file.Seek(0, SeekOrigin.End);
        Loaded = known.Count;
    }

    /// <summary>Reads the other workers' files of the same detector, without writing them: their answers are as good.</summary>
    private void LoadSiblings(string directory, string stem, string ownPath)
    {
        IEnumerable<string> siblings = Directory
            .EnumerateFiles(directory, $"{stem}*.readings")
            .Where(p => !string.Equals(Path.GetFullPath(p), Path.GetFullPath(ownPath), StringComparison.OrdinalIgnoreCase))
            .Where(p => IsSiblingName(Path.GetFileName(p), stem))
            .Order(StringComparer.OrdinalIgnoreCase);

        foreach (string sibling in siblings)
        {
            using var reader = new FileStream(sibling, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            byte[] bytes = new byte[reader.Length];
            reader.ReadExactly(bytes);
            for (int i = 0; i < bytes.Length / RecordBytes; i++)
            {
                ReadOnlySpan<byte> record = bytes.AsSpan(i * RecordBytes, RecordBytes);
                var id = new Guid(record[..IdBytes]);
                if (!known.ContainsKey(id))
                {
                    known[id] = record[IdBytes] == 0
                        ? null
                        : new KeyScores(MemoryMarshal.Cast<byte, float>(record[(IdBytes + 1)..]).ToArray());
                }
            }
        }

        Loaded = known.Count;
    }

    /// <summary><c>{stem}.readings</c> or <c>{stem}.w{n}.readings</c>, and not another identity that starts the same.</summary>
    private static bool IsSiblingName(string fileName, string stem)
    {
        if (string.Equals(fileName, $"{stem}.readings", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string prefix = $"{stem}.w";
        const string Suffix = ".readings";
        return fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && fileName.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)
            && fileName.Length > prefix.Length + Suffix.Length
            && fileName[prefix.Length..^Suffix.Length].All(char.IsAsciiDigit);
    }

    private void Remember(Guid id, KeyScores? scores)
    {
        known[id] = scores;

        Span<byte> record = stackalloc byte[RecordBytes];
        id.TryWriteBytes(record);
        if (scores is not null)
        {
            record[IdBytes] = 1;
            scores.AsSpan().CopyTo(MemoryMarshal.Cast<byte, float>(record[(IdBytes + 1)..]));
        }

        file.Write(record);
    }
}
