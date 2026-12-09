// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Text;

namespace TrayKey.Core.Logging;

/// <summary>A diagnostic log in a file that cannot grow without bound: at its size cap it is moved aside as <c>.1</c>, replacing the one before, so
/// the folder holds at most two files. It also keeps the latest events of this run in memory, for "copy diagnostics". It writes only when
/// something is recorded, which is rare, so an idle app never touches the disk; a write that fails is counted in
/// <see cref="DroppedWrites"/>, not thrown. The user's profile folder is written as <c>%USERPROFILE%</c> in every message. Thread-safe.</summary>
public sealed class RollingFileLog : IDiagnosticLog
{
    private const string FileName = "traykey.log";

    private readonly Lock gate = new();
    private readonly Queue<DiagnosticEvent> recent = new();
    private readonly string directory;
    private readonly long maxFileBytes;
    private readonly int memoryEvents;
    private readonly TimeProvider clock;

    /// <param name="directory">Where the log lives; created when the first event is written.</param>
    /// <param name="maxFileBytes">Size at which the file is rolled. The folder holds at most twice this.</param>
    /// <param name="memoryEvents">How many recent events to keep in memory.</param>
    /// <param name="clock">Where the time of each event comes from.</param>
    /// <param name="verbose">Whether the details are kept too (<see cref="DiagnosticLogExtensions.Detail"/>): a beta build's log.</param>
    public RollingFileLog(
        string directory, long maxFileBytes = 256 * 1024, int memoryEvents = 200, TimeProvider? clock = null, bool verbose = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFileBytes, 1024);
        ArgumentOutOfRangeException.ThrowIfLessThan(memoryEvents, 1);
        this.directory = directory;
        this.maxFileBytes = maxFileBytes;
        this.memoryEvents = memoryEvents;
        this.clock = clock ?? TimeProvider.System;
        Verbose = verbose;
    }

    /// <summary>Whether the details are kept too.</summary>
    public bool Verbose { get; }

    /// <summary>The folder the log is written to.</summary>
    public string Folder => directory;

    /// <summary>The file being written.</summary>
    public string FilePath => Path.Combine(directory, FileName);

    /// <summary>How many events could not be written to disk.</summary>
    public int DroppedWrites { get; private set; }

    public void Record(string category, string message)
    {
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(message);
        var entry = new DiagnosticEvent(clock.GetLocalNow(), category, OneLine(ProfilePaths.Hide(message)));
        lock (gate)
        {
            recent.Enqueue(entry);
            while (recent.Count > memoryEvents)
            {
                recent.Dequeue();
            }

            Append(Format(entry));
        }
    }

    public IReadOnlyList<DiagnosticEvent> Recent(int count)
    {
        lock (gate)
        {
            return [.. recent.Skip(Math.Max(0, recent.Count - count))];
        }
    }

    /// <summary>One event as it is written to the file: local time with its offset, category, message.</summary>
    public static string Format(DiagnosticEvent entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return string.Create(CultureInfo.InvariantCulture, $"{entry.At:yyyy-MM-dd HH:mm:ss.fff zzz} [{entry.Category}] {entry.Message}");
    }

    private static string OneLine(string message) =>
        message.ReplaceLineEndings(" | ");

    private void Append(string line)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var file = new FileInfo(FilePath);
            int lineBytes = Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
            if (file.Exists && file.Length + lineBytes > maxFileBytes)
            {
                try
                {
                    File.Move(FilePath, FilePath + ".1", overwrite: true);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The old file is open elsewhere. Keep writing to this one, a little over its cap,
                    // rather than lose the event: the next roll will catch up.
                }
            }

            File.AppendAllText(FilePath, line + Environment.NewLine);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DroppedWrites++;
        }
    }
}
