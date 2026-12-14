// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using System.Security.Cryptography;

namespace TrayKey.Tray.Tests;

/// <summary>The update's hand-off to Setup with a fake in place of Windows: nothing here ever starts a real process.</summary>
public sealed class UpdateHandOffTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-handoff-");
    private readonly List<string> log = [];
    private readonly List<ProcessStartInfo> started = [];

    public void Dispose() => directory.Delete(recursive: true);

    private string Updates => Path.Combine(directory.FullName, "updates");

    private string AppFolder => Path.Combine(directory.FullName, "Program Files", "TrayKey") + Path.DirectorySeparatorChar;

    private UpdateHandOff HandOff(Func<ProcessStartInfo, bool>? start = null) => new(
        start ?? (info =>
        {
            started.Add(info);
            return true;
        }), log.Add);

    private (UpdateDownload Download, string Path) Download(string content = "pretend setup program")
    {
        string path = Path.Combine(Updates, "1.5.0", "TrayKey-1.5.0-setup.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        return (UpdateDownload.Ready(path, hash, "1.5.0"), path);
    }

    [Fact]
    public void AVerifiedFile_IsStartedWithSetupsArguments_NotThroughTheShell()
    {
        (UpdateDownload download, string path) = Download();

        UpdateHandOff.Outcome outcome = HandOff().Start(download, AppFolder, Updates);

        Assert.Equal(UpdateHandOff.Outcome.Started, outcome);
        ProcessStartInfo info = Assert.Single(started);
        Assert.Equal(path, info.FileName);
        Assert.False(info.UseShellExecute);
        Assert.Equal(SetupArguments.For(AppFolder, Path.Combine(Updates, "setup.log")), info.Arguments);
        Assert.Contains("/UPDATEDBYAPP", info.Arguments, StringComparison.Ordinal);
        Assert.Equal(Path.GetTempPath(), info.WorkingDirectory);
    }

    [Fact]
    public void WhileSetupIsBeingStarted_TheFileCannotBeChangedOrDeleted()
    {
        (UpdateDownload download, string path) = Download();
        bool writeRefused = false;
        bool deleteRefused = false;
        bool readAllowed = false;

        UpdateHandOff.Outcome outcome = HandOff(_ =>
        {
            writeRefused = Refused(() => File.WriteAllText(path, "swapped"));
            deleteRefused = Refused(() => File.Delete(path));
            using var other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            readAllowed = other.Length > 0;
            return true;
        }).Start(download, AppFolder, Updates);

        Assert.Equal(UpdateHandOff.Outcome.Started, outcome);
        Assert.True(writeRefused);
        Assert.True(deleteRefused);
        Assert.True(readAllowed);
        File.WriteAllText(path, "free again once started");
    }

    private static bool Refused(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    [Fact]
    public void AFileChangedSinceItWasVerified_IsDeleted_AndNeverStarted()
    {
        (UpdateDownload download, string path) = Download();
        File.WriteAllText(path, "something else entirely");

        UpdateHandOff.Outcome outcome = HandOff().Start(download, AppFolder, Updates);

        Assert.Equal(UpdateHandOff.Outcome.ChecksumMismatch, outcome);
        Assert.Empty(started);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AFileOutsideTheUpdatesFolder_IsNeverStarted()
    {
        string outside = Path.Combine(directory.FullName, "elsewhere.exe");
        File.WriteAllText(outside, "x");
        string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(outside)));

        UpdateHandOff.Outcome outcome = HandOff().Start(UpdateDownload.Ready(outside, hash, "1.5.0"), AppFolder, Updates);

        Assert.Equal(UpdateHandOff.Outcome.CouldNotStart, outcome);
        Assert.Empty(started);
        Assert.True(File.Exists(outside));
    }

    [Fact]
    public void APathThatClimbsOutOfTheUpdatesFolder_IsNeverStarted()
    {
        string outside = Path.Combine(directory.FullName, "elsewhere.exe");
        File.WriteAllText(outside, "x");
        Directory.CreateDirectory(Updates);
        string climbing = Path.Combine(Updates, "..", "elsewhere.exe");
        string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(outside)));

        UpdateHandOff.Outcome outcome = HandOff().Start(UpdateDownload.Ready(climbing, hash, "1.5.0"), AppFolder, Updates);

        Assert.Equal(UpdateHandOff.Outcome.CouldNotStart, outcome);
        Assert.Empty(started);
    }

    [Fact]
    public void ADownloadThatIsNotReady_IsNeverStarted()
    {
        UpdateHandOff.Outcome outcome = HandOff().Start(UpdateDownload.Failed(DownloadOutcome.NetworkFailed), AppFolder, Updates);

        Assert.Equal(UpdateHandOff.Outcome.CouldNotStart, outcome);
        Assert.Empty(started);
    }

    [Fact]
    public void AFileThatIsGone_CouldNotBeStarted()
    {
        (UpdateDownload download, string path) = Download();
        File.Delete(path);

        Assert.Equal(UpdateHandOff.Outcome.CouldNotStart, HandOff().Start(download, AppFolder, Updates));
        Assert.Empty(started);
    }

    [Fact]
    public void WhenWindowsWillNotStartIt_TheOutcomeSaysSo_AndTheFileIsLeftForTheCaller()
    {
        (UpdateDownload download, string path) = Download();

        UpdateHandOff.Outcome outcome = HandOff(_ => false).Start(download, AppFolder, Updates);

        Assert.Equal(UpdateHandOff.Outcome.CouldNotStart, outcome);
        Assert.True(File.Exists(path));
        Assert.Contains(log, line => line.Contains("would not start", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePathsNeverReachTheLog()
    {
        (UpdateDownload download, _) = Download();

        HandOff().Start(download, AppFolder, Updates);
        HandOff(_ => false).Start(download, AppFolder, Updates);

        Assert.DoesNotContain(log, line => line.Contains(directory.FullName, StringComparison.OrdinalIgnoreCase));
    }
}
