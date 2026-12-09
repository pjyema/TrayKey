// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Logging;

namespace TrayKey.Tray.Tests;

/// <summary>The promoter with a fake store, a timer fired by hand and a request file in a folder of its own: what it writes, when it looks again and
/// when it lets the request go. The real registry is never touched.</summary>
public sealed class TrayIconPromoterTests : IDisposable
{
    private const string Exe = @"D:\Apps\TrayKey\TrayKey.exe";

    private readonly string folder = Directory.CreateTempSubdirectory("traykey-promoter-").FullName;
    private readonly FakeStore store = new();
    private readonly FakeTimer timer = new();
    private readonly ListLog log = new();

    private string RequestFile => Path.Combine(folder, TrayIconPromotion.RequestFileName);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private TrayIconPromoter Promoter() => new(store, RequestFile, Exe, timer, log, _ => string.Empty);

    private void Request(string path) => File.WriteAllText(RequestFile, path);

    [Fact]
    public void WithNoRequest_NothingIsReadAndNoTimerIsArmed()
    {
        store.Add("1", Exe);
        Promoter().Start();
        Assert.Equal(0, store.Reads);
        Assert.Equal(0, timer.Arms);
        Assert.Empty(store.Promoted);
    }

    [Fact]
    public void ARequestForThisCopy_PromotesItsEntry_AndIsDeleted()
    {
        store.Add("1", Exe);
        store.Add("2", @"C:\Other\Other.exe");
        Request(Exe);
        Promoter().Start();
        Assert.Equal(["1"], store.Promoted);
        Assert.False(File.Exists(RequestFile));
        Assert.Equal(0, timer.Arms);
        Assert.Contains(log.Lines, line => line.Contains("as asked in setup", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEntryThatAlreadyShows_IsNotWrittenAgain()
    {
        store.Add("1", Exe, promoted: 1);
        Request(Exe);
        Promoter().Start();
        Assert.Empty(store.Promoted);
        Assert.False(File.Exists(RequestFile));
    }

    [Fact]
    public void BeforeExplorerHasTheEntry_ItLooksAgainLater_AndPromotesWhenItAppears()
    {
        Request(Exe);
        Promoter().Start();
        Assert.Equal(1, timer.Arms);
        Assert.Equal(TimeSpan.FromSeconds(2), timer.Delay);

        timer.Fire();
        Assert.Equal(2, timer.Arms);

        store.Add("7", Exe);
        timer.Fire();
        Assert.Equal(["7"], store.Promoted);
        Assert.False(File.Exists(RequestFile));
        Assert.Equal(2, timer.Arms);
    }

    [Fact]
    public void AfterTheLastLook_ItStops_AndKeepsTheRequestForTheNextStart()
    {
        Request(Exe);
        Promoter().Start();
        while (timer.Pending)
        {
            timer.Fire();
        }

        Assert.Equal(5, timer.Arms);
        Assert.True(File.Exists(RequestFile));
        Assert.Contains(log.Lines, line => line.Contains("waits for the next start", StringComparison.Ordinal));
    }

    [Fact]
    public void WhereWindowsKeepsNoSettings_TheRequestIsDropped()
    {
        store.Exists = false;
        Request(Exe);
        Promoter().Start();
        Assert.False(File.Exists(RequestFile));
        Assert.Equal(0, timer.Arms);
    }

    [Fact]
    public void AnotherCopysRequest_IsLeftForIt()
    {
        store.Add("1", Exe);
        Request(@"D:\Portable\TrayKey.exe");
        Promoter().Start();
        Assert.Empty(store.Promoted);
        Assert.True(File.Exists(RequestFile));
        Assert.Equal(0, timer.Arms);
    }

    [Fact]
    public void AStoreThatRefuses_IsLogged_AndTheRequestKept()
    {
        store.Add("1", Exe);
        store.Refuse = true;
        Request(Exe);
        Promoter().Start();
        Assert.True(File.Exists(RequestFile));
        Assert.Contains(log.Lines, line => line.Contains("UnauthorizedAccessException", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLogNeverNamesThePath()
    {
        store.Add("1", Exe);
        Request(Exe);
        Promoter().Start();
        Assert.DoesNotContain(log.Lines, line => line.Contains("TrayKey.exe", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class FakeStore : INotifyIconStore
    {
        private readonly List<NotifyIconEntry> entries = [];

        public bool Exists { get; set; } = true;

        public bool Refuse { get; set; }

        public int Reads { get; private set; }

        public List<string> Promoted { get; } = [];

        public void Add(string id, string path, int? promoted = null) => entries.Add(new NotifyIconEntry(id, path, promoted));

        public IReadOnlyList<NotifyIconEntry> Entries()
        {
            Reads++;
            return [.. entries];
        }

        public void Promote(string id)
        {
            if (Refuse)
            {
                throw new UnauthorizedAccessException();
            }

            Promoted.Add(id);
        }
    }

    private sealed class FakeTimer : IOneShotTimer
    {
        private Action? elapsed;

        public int Arms { get; private set; }

        public TimeSpan? Delay { get; private set; }

        public bool Pending => elapsed is not null;

        public void Arm(TimeSpan delay, Action elapsed)
        {
            Arms++;
            Delay = delay;
            this.elapsed = elapsed;
        }

        public void Cancel() => elapsed = null;

        public void Fire()
        {
            Action? due = elapsed;
            elapsed = null;
            due?.Invoke();
        }

        public void Dispose() => Cancel();
    }

    private sealed class ListLog : IDiagnosticLog
    {
        public List<string> Lines { get; } = [];

        public void Record(string category, string message) => Lines.Add($"{category}: {message}");

        public IReadOnlyList<DiagnosticEvent> Recent(int count) => [];
    }
}
