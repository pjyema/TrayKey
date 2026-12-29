// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Audio.Tags;

/// <summary>
/// Puts a key and a BPM into a file without ever editing it: the file is copied beside itself, the copy is tagged, flushed to the disk and
/// checked, and only then takes the original's place. A crash, a full disk or a failed check leaves the original byte for byte; the most a
/// crash leaves behind is the copy (<c>~traykey-*.tmp</c>) or, between the two steps of the swap, the old file (<c>*.traykey-backup</c>).
/// The check does not ask the tag library what it kept: <see cref="TagSnapshot"/> reads both files' structure itself, and anything but the
/// two tags that differs throws the copy away.
/// </summary>
public static class TagWriter
{
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);
    private const int HandleDiskFull = unchecked((int)0x80070027);
    private const int DiskFull = unchecked((int)0x80070070);
    private const int LongestBackupStem = 150;

    /// <summary>Writes <paramref name="wanted"/> into <paramref name="path"/>: each value goes into its tag only if the file has none, or
    /// <paramref name="replaceExisting"/> says to overwrite it; a <c>null</c> value is never written and never removes a tag. Never throws for
    /// anything the file or the disk does.</summary>
    public static TagWriteResult Write(string path, TagValues wanted, bool replaceExisting) => Write(path, wanted, replaceExisting, null);

    /// <summary>What a write of <paramref name="wanted"/> into a file tagged <paramref name="current"/> would change: <c>null</c> for a tag that
    /// stays as it is.</summary>
    public static TagValues Changes(TagValues current, TagValues wanted, bool replaceExisting)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(wanted);
        return new TagValues(Change(current.Key, wanted.Key, replaceExisting), Change(current.Bpm, wanted.Bpm, replaceExisting));
    }

    /// <param name="path">The file.</param>
    /// <param name="wanted">The values to write.</param>
    /// <param name="replaceExisting">Whether a tag that is there is overwritten.</param>
    /// <param name="afterTagging">Called with the copy's path once it has been tagged, before it is checked: a test fails or damages it
    /// there.</param>
    internal static TagWriteResult Write(string path, TagValues wanted, bool replaceExisting, Action<string>? afterTagging)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(wanted);

        if (AudioFileTags.FormatOf(path) is not { } format)
        {
            return new TagWriteResult(TagWriteOutcome.NotWritable);
        }

        TagValues? current = null;
        try
        {
            // A link is followed, so that the file it names is the one swapped and the link stays a link.
            string target = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? Path.GetFullPath(path);
            if ((File.GetAttributes(target) & FileAttributes.ReadOnly) != 0)
            {
                return new TagWriteResult(TagWriteOutcome.ReadOnly, AudioFileTags.Read(path));
            }

            // Fails if any program has the file open, even only to read it: a player or a DJ program would keep the old file.
            using (new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
            }

            // Held until the swap is done, so that nobody writes to the file between the copy and the swap.
            using var guard = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

            current = AudioFileTags.ReadExact(target, format);
            TagValues changes = Changes(current, wanted, replaceExisting);
            if (changes == TagValues.None)
            {
                return new TagWriteResult(TagWriteOutcome.Unchanged, current);
            }

            return Rewrite(target, format, current, changes, afterTagging);
        }
        catch (IOException exception) when (exception.HResult is SharingViolation or LockViolation)
        {
            return Failure(TagWriteOutcome.InUse, current, exception);
        }
        catch (IOException exception) when (exception.HResult is DiskFull or HandleDiskFull)
        {
            return Failure(TagWriteOutcome.DiskFull, current, exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Failure(TagWriteOutcome.ReadOnly, current, exception);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or TagLib.CorruptFileException
            or TagLib.UnsupportedFormatException or EndOfStreamException)
        {
            return Failure(TagWriteOutcome.Unsupported, current, exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The tag library throws all sorts of things for a file it does not understand; whatever it was, the original was not touched.
            return Failure(TagWriteOutcome.Failed, current, exception);
        }
    }

    private static TagWriteResult Rewrite(
        string target, AudioTagFormat format, TagValues current, TagValues changes, Action<string>? afterTagging)
    {
        TagSnapshot before = TagSnapshot.Of(target, format);
        string folder = Path.GetDirectoryName(target)!;
        string copy = Path.Combine(folder, $"~traykey-{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(target, copy);
            AudioFileTags.Apply(copy, format, changes);
            if (format == AudioTagFormat.Mp3)
            {
                RestoreId3v1(target, copy);
            }

            afterTagging?.Invoke(copy);

            using (var written = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                written.Flush(flushToDisk: true);
            }

            var expected = new TagValues(changes.Key ?? current.Key, changes.Bpm ?? current.Bpm);
            if (!before.IsKeptBy(TagSnapshot.Of(copy, format)) || AudioFileTags.ReadExact(copy, format) != expected)
            {
                return new TagWriteResult(TagWriteOutcome.NotSafe, current);
            }

            Swap(copy, target);
            return new TagWriteResult(TagWriteOutcome.Written, expected);
        }
        finally
        {
            Discard(copy);
        }
    }

    /// <summary>The library rewrites the old 128-byte tag at the end of an MP3 in its own way (padding, above all). It holds neither a key nor
    /// a BPM, so the original's bytes go back.</summary>
    private static void RestoreId3v1(string target, string copy)
    {
        using var from = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var to = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (from.Length < 128 || to.Length < 128)
        {
            return;
        }

        byte[] original = new byte[128], written = new byte[128];
        from.Position = from.Length - 128;
        from.ReadExactly(original);
        to.Position = to.Length - 128;
        to.ReadExactly(written);
        if (original.AsSpan().StartsWith("TAG"u8) && written.AsSpan().StartsWith("TAG"u8))
        {
            to.Position = to.Length - 128;
            to.Write(original);
        }
    }

    /// <summary>The value to write into a tag that holds <paramref name="current"/>, or <c>null</c> to leave it.</summary>
    private static string? Change(string? current, string? wanted, bool replace) =>
        wanted is not null && (current is null || (replace && current != wanted)) ? wanted : null;

    /// <summary>Puts the copy in the original's place, keeping the original under another name until the copy is there.</summary>
    private static void Swap(string copy, string target)
    {
        string name = Path.GetFileName(target);
        string backup = Path.Combine(
            Path.GetDirectoryName(target)!,
            $"{name[..Math.Min(name.Length, LongestBackupStem)]}.{Guid.NewGuid().ToString("N")[..8]}.traykey-backup");
        try
        {
            // Keeps the original's creation time, permissions and other streams.
            File.Replace(copy, target, backup, ignoreMetadataErrors: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            if (!File.Exists(target))
            {
                File.Move(backup, target);
                throw;
            }

            // Some drives (network shares, some USB file systems) cannot replace; a rename over the original is one step there too.
            File.Move(copy, target, overwrite: true);
        }

        Discard(backup);
    }

    private static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A leftover copy costs disk space and nothing else.
        }
    }

    private static TagWriteResult Failure(TagWriteOutcome outcome, TagValues? current, Exception exception) =>
        new(outcome, current, $"{exception.GetType().Name} (0x{exception.HResult:X8})");
}
