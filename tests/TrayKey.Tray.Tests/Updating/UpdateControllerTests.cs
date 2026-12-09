// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The update controller with a checker and a timer that are fakes: what an automatic and a manual look do, what they save, what they say
/// and
/// when they arm the timer. No window, no clock and no network.</summary>
public sealed class UpdateControllerTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);

    private readonly Rig rig = new();

    public void Dispose() => rig.Dispose();

    private static ReleaseInfo Release(string version) => new(
        version, ReleaseLinks.PageFor("v" + version)!, "notes", Installer: null, Checksums: null);

    private static UpdateCheckResult Newer(string version) => UpdateCheckResult.Newer(Release(version));

    private sealed class FakeTimer : IOneShotTimer
    {
        private Action? elapsed;
        private TaskCompletionSource armed = new();

        public TimeSpan? Delay { get; private set; }

        public int Arms { get; private set; }

        public int Cancels { get; private set; }

        public void Arm(TimeSpan delay, Action elapsed)
        {
            Delay = delay;
            this.elapsed = elapsed;
            Arms++;
            armed.TrySetResult();
        }

        public void Cancel()
        {
            Delay = null;
            elapsed = null;
            Cancels++;
        }

        /// <summary>Fires what is armed, as the clock would, and waits until the look it starts has ended and armed the next one.</summary>
        public async Task FireAsync()
        {
            Action due = elapsed ?? throw new InvalidOperationException("nothing is armed");
            armed = new TaskCompletionSource();
            elapsed = null;
            Delay = null;
            due();
            await armed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }

        /// <summary>Fires what is armed and gives a look that arms nothing a moment to start; for a look that must not happen.</summary>
        public void FireAndForget()
        {
            Action due = elapsed ?? throw new InvalidOperationException("nothing is armed");
            elapsed = null;
            due();
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeChecker(Func<Task<UpdateCheckResult>> answer) : IUpdateChecker
    {
        public int Calls { get; private set; }

        public string? AskedAbout { get; private set; }

        public CancellationToken Token { get; private set; }

        public Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken cancellationToken)
        {
            Calls++;
            AskedAbout = currentVersion;
            Token = cancellationToken;
            return answer();
        }
    }

    private sealed class Rig : IDisposable
    {
        public Rig()
        {
            Controller = new UpdateController(
                Checker, "1.0.0", () => Settings, change => Settings = change(Settings), () => Now, Timer, Log.Add);
            Controller.Told += (_, result) => Told.Add(result);
            Controller.AvailableChanged += (_, release) => Available.Add(release?.Version);
        }

        public TraySettings Settings { get; set; } = new();

        public DateTimeOffset Now { get; set; } = Start;

        public FakeTimer Timer { get; } = new();

        public Func<Task<UpdateCheckResult>> Answer { get; set; } = () => Task.FromResult(UpdateCheckResult.UpToDate);

        public FakeChecker Checker => checker ??= new FakeChecker(() => Answer());

        private FakeChecker? checker;

        public UpdateController Controller { get; }

        public List<UpdateCheckResult> Told { get; } = [];

        public List<string?> Available { get; } = [];

        public List<string> Log { get; } = [];

        public void Dispose() => Controller.Dispose();
    }

    [Fact]
    public void ThereIsNothingArmedUntilTheControllerIsAskedToSchedule()
    {
        Assert.Equal(0, rig.Timer.Arms);
        Assert.Null(rig.Controller.Available);
    }

    [Fact]
    public void AtStart_AMinuteIsArmed_WhenNoLookWasMade()
    {
        rig.Controller.Reschedule();

        Assert.Equal(TimeSpan.FromMinutes(1), rig.Timer.Delay);
    }

    [Fact]
    public void AtStart_TheRestOfTheDayIsWaited_WhenALookWasMadeRecently()
    {
        rig.Settings = new TraySettings { LastUpdateCheck = Start - TimeSpan.FromHours(5) };

        rig.Controller.Reschedule();

        Assert.Equal(TimeSpan.FromHours(19), rig.Timer.Delay);
    }

    [Fact]
    public void WithTheSettingOff_NothingIsArmed_AndWhatWasArmedIsCancelled()
    {
        rig.Controller.Reschedule();
        rig.Settings = new TraySettings { CheckForUpdates = false };

        rig.Controller.Reschedule();

        Assert.Null(rig.Timer.Delay);
        Assert.Equal(1, rig.Timer.Cancels);
    }

    [Fact]
    public async Task AnAutomaticLook_FindingANewVersion_TellsOnce_SavesWhatItDid_AndArmsTheNextDayOnly()
    {
        rig.Answer = () => Task.FromResult(Newer("1.5.0"));
        rig.Controller.Reschedule();

        await rig.Timer.FireAsync();

        Assert.Equal("1.0.0", rig.Checker.AskedAbout);
        UpdateCheckResult told = Assert.Single(rig.Told);
        Assert.Equal("1.5.0", told.Release!.Version);
        Assert.Equal("1.5.0", rig.Settings.AnnouncedUpdateVersion);
        Assert.Equal(Start, rig.Settings.LastUpdateCheck);
        Assert.Equal("1.5.0", rig.Controller.Available!.Version);
        Assert.Equal(["1.5.0"], rig.Available);
        Assert.Equal(TimeSpan.FromHours(24), rig.Timer.Delay);
        Assert.Equal(2, rig.Timer.Arms);      // the first minute, then one day: nothing between
    }

    [Fact]
    public async Task AnAutomaticLook_DoesNotAnnounceTheSameVersionAgain_ButStillKnowsItIsAvailable()
    {
        rig.Answer = () => Task.FromResult(Newer("1.5.0"));
        rig.Settings = new TraySettings { AnnouncedUpdateVersion = "1.5.0" };
        rig.Controller.Reschedule();

        await rig.Timer.FireAsync();

        Assert.Empty(rig.Told);
        Assert.Equal("1.5.0", rig.Controller.Available!.Version);
        Assert.Equal(["1.5.0"], rig.Available);
    }

    [Fact]
    public async Task AnAutomaticLook_AnnouncesAVersionNewerThanTheOneAlreadyAnnounced()
    {
        rig.Settings = new TraySettings { AnnouncedUpdateVersion = "1.5.0" };
        rig.Answer = () => Task.FromResult(Newer("1.6.0"));
        rig.Controller.Reschedule();

        await rig.Timer.FireAsync();

        Assert.Equal("1.6.0", Assert.Single(rig.Told).Release!.Version);
        Assert.Equal("1.6.0", rig.Settings.AnnouncedUpdateVersion);
    }

    [Theory]
    [InlineData(UpdateOutcome.UpToDate)]
    [InlineData(UpdateOutcome.CouldNotCheck)]
    public async Task AnAutomaticLook_ThatFindsNothingNewOrFails_SaysNothing_ButIsRemembered(UpdateOutcome outcome)
    {
        rig.Answer = () => Task.FromResult(outcome == UpdateOutcome.UpToDate ? UpdateCheckResult.UpToDate : UpdateCheckResult.CouldNotCheck);
        rig.Controller.Reschedule();

        await rig.Timer.FireAsync();

        Assert.Empty(rig.Told);
        Assert.Equal(Start, rig.Settings.LastUpdateCheck);
        Assert.Equal(TimeSpan.FromHours(24), rig.Timer.Delay);
    }

    [Fact]
    public void WhenTheSettingWasTurnedOffBeforeTheTimerFired_NoLookIsMade()
    {
        rig.Controller.Reschedule();
        rig.Settings = new TraySettings { CheckForUpdates = false };

        rig.Timer.FireAndForget();

        Assert.Equal(0, rig.Checker.Calls);
        Assert.Equal(1, rig.Timer.Arms);
    }

    [Theory]
    [InlineData(UpdateOutcome.NewerAvailable)]
    [InlineData(UpdateOutcome.UpToDate)]
    [InlineData(UpdateOutcome.CouldNotCheck)]
    public async Task AManualLook_AlwaysTellsWhatItFound(UpdateOutcome outcome)
    {
        rig.Answer = () => Task.FromResult(outcome switch
        {
            UpdateOutcome.NewerAvailable => Newer("1.5.0"),
            UpdateOutcome.UpToDate => UpdateCheckResult.UpToDate,
            _ => UpdateCheckResult.CouldNotCheck,
        });

        await rig.Controller.CheckNowAsync();

        Assert.Equal(outcome, Assert.Single(rig.Told).Outcome);
        Assert.Equal(Start, rig.Settings.LastUpdateCheck);
    }

    [Fact]
    public async Task AManualLook_TellsAgainEvenForAVersionAlreadyAnnounced_AndMakesItTheOneThatIsNotRepeated()
    {
        rig.Answer = () => Task.FromResult(Newer("1.5.0"));

        await rig.Controller.CheckNowAsync();
        await rig.Controller.CheckNowAsync();
        rig.Controller.Reschedule();
        await rig.Timer.FireAsync();

        Assert.Equal(2, rig.Told.Count);      // both manual; the automatic one found the version told of already
        Assert.Equal("1.5.0", rig.Settings.AnnouncedUpdateVersion);
    }

    [Fact]
    public async Task AManualLook_MovesTheAutomaticOneToADayLater()
    {
        rig.Controller.Reschedule();
        Assert.Equal(TimeSpan.FromMinutes(1), rig.Timer.Delay);

        await rig.Controller.CheckNowAsync();

        Assert.Equal(TimeSpan.FromHours(24), rig.Timer.Delay);
    }

    [Fact]
    public async Task AManualLook_WithAutomaticOff_ArmsNothing()
    {
        rig.Settings = new TraySettings { CheckForUpdates = false };

        await rig.Controller.CheckNowAsync();

        Assert.Null(rig.Timer.Delay);
        Assert.Equal(0, rig.Timer.Arms);
        Assert.Single(rig.Told);
    }

    [Fact]
    public async Task ACheckerThatThrows_IsCouldNotCheck_NotAnException()
    {
        rig.Answer = () => throw new InvalidOperationException("a broken component");

        UpdateCheckResult result = await rig.Controller.CheckNowAsync();

        Assert.Equal(UpdateOutcome.CouldNotCheck, result.Outcome);
        Assert.Contains(rig.Log, line => line.Contains("InvalidOperationException", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACheckerThatReturnsNull_IsCouldNotCheckToo()
    {
        rig.Answer = () => Task.FromResult<UpdateCheckResult>(null!);

        Assert.Equal(UpdateOutcome.CouldNotCheck, (await rig.Controller.CheckNowAsync()).Outcome);
    }

    [Fact]
    public async Task OnlyOneLookRunsAtATime_ASecondRequestGetsTheFirstsAnswer()
    {
        var release = new TaskCompletionSource<UpdateCheckResult>();
        rig.Answer = () => release.Task;

        Task<UpdateCheckResult> first = rig.Controller.CheckNowAsync();
        Task<UpdateCheckResult> second = rig.Controller.CheckNowAsync();
        release.SetResult(Newer("1.5.0"));

        Assert.Equal("1.5.0", (await first).Release!.Version);
        Assert.Equal("1.5.0", (await second).Release!.Version);
        Assert.Equal(1, rig.Checker.Calls);
    }

    [Fact]
    public async Task TheKnownUpdate_GoesWhenALaterLookFindsNone_AndStaysWhenItCouldNotAsk()
    {
        rig.Answer = () => Task.FromResult(Newer("1.5.0"));
        await rig.Controller.CheckNowAsync();
        rig.Answer = () => Task.FromResult(UpdateCheckResult.CouldNotCheck);
        await rig.Controller.CheckNowAsync();
        Assert.Equal("1.5.0", rig.Controller.Available!.Version);

        rig.Answer = () => Task.FromResult(UpdateCheckResult.UpToDate);
        await rig.Controller.CheckNowAsync();

        Assert.Null(rig.Controller.Available);
        Assert.Equal(["1.5.0", null], rig.Available);
    }

    [Fact]
    public async Task Disposing_StopsALookThatIsWaiting()
    {
        var release = new TaskCompletionSource<UpdateCheckResult>();
        rig.Answer = () => release.Task;
        Task<UpdateCheckResult> look = rig.Controller.CheckNowAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);

        rig.Controller.Dispose();

        Assert.True(rig.Checker.Token.IsCancellationRequested);
        release.SetResult(UpdateCheckResult.CouldNotCheck);
        await look;
    }

    [Fact]
    public async Task AfterDisposing_NothingIsArmed_EvenByALookThatEndsLate()
    {
        var release = new TaskCompletionSource<UpdateCheckResult>();
        rig.Answer = () => release.Task;
        Task<UpdateCheckResult> look = rig.Controller.CheckNowAsync();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        rig.Controller.Dispose();

        release.SetResult(UpdateCheckResult.UpToDate);
        await look;
        rig.Controller.Reschedule();

        Assert.Equal(0, rig.Timer.Arms);
    }
}
