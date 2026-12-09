// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The details a beta build's log keeps and a release's does not.</summary>
public sealed class DetailLogTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("traykey-detail-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public void ADetail_IsWritten_OnlyByAVerboseLog()
    {
        var quiet = new RollingFileLog(Path.Combine(directory.FullName, "quiet"));
        var verbose = new RollingFileLog(Path.Combine(directory.FullName, "verbose"), verbose: true);

        quiet.Detail("menu", "clicked: Settings");
        verbose.Detail("menu", "clicked: Settings");

        Assert.False(File.Exists(quiet.FilePath));
        Assert.Empty(quiet.Recent(10));
        Assert.EndsWith("[menu] clicked: Settings", Assert.Single(File.ReadAllLines(verbose.FilePath)), StringComparison.Ordinal);
    }

    [Fact]
    public void ARecord_IsWrittenByBoth()
    {
        var quiet = new RollingFileLog(Path.Combine(directory.FullName, "quiet"));
        var verbose = new RollingFileLog(Path.Combine(directory.FullName, "verbose"), verbose: true);

        quiet.Record("app", "quit");
        verbose.Record("app", "quit");

        Assert.Single(File.ReadAllLines(quiet.FilePath));
        Assert.Single(File.ReadAllLines(verbose.FilePath));
    }

    [Fact]
    public void ALogThatKeepsNothing_IsNotVerbose_AndAskingItForADetailIsHarmless()
    {
        IDiagnosticLog none = NullDiagnosticLog.Instance;

        Assert.False(none.Verbose);
        none.Detail("menu", "clicked: Settings");
        Assert.Empty(none.Recent(10));
        Assert.Throws<ArgumentNullException>(() => DiagnosticLogExtensions.Detail(null!, "menu", "x"));
    }
}
