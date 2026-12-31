// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The loop behind the panel's live bars: it tells the panel when the notes change and when they stop, and no more than that.
/// Run on a real buffer with a profiler that always hears the same thing, so that what it says is what the loop decides.
/// </summary>
public class LiveNotesFeedTests
{
    private const int Rate = 1000;

    /// <summary>Hears the same twelve notes whenever it is asked, or, on request, a different set.</summary>
    private sealed class FixedProfiler : IPitchProfiler
    {
        private PitchProfile profile = Profile(1, 0.2);

        public int RequiredSampleRate => Rate;

        public int MinimumSampleCount => Rate / 2;

        public void Change() => profile = Profile(0.3, 1);

        public bool TryProfile(ReadOnlySpan<float> monoSamples, out PitchProfile? result)
        {
            result = profile;
            return true;
        }

        private static PitchProfile Profile(double first, double rest)
        {
            double[] energies = [.. Enumerable.Repeat(rest, PitchProfile.Count)];
            energies[0] = first;
            energies[1] = 0.5;
            Assert.True(PitchProfile.TryCreate(energies, out PitchProfile? made));
            return made!;
        }
    }

    private sealed class Run : IAsyncDisposable
    {
        private readonly CancellationTokenSource stop = new();
        private readonly List<PitchProfile?> told = [];
        private readonly Task loop;
        private long now;

        public Run(ListeningBuffer buffer, FixedProfiler profiler)
        {
            var live = new LiveNotes(buffer, profiler, windowSeconds: 1);
            loop = Task.Run(() => LiveNotesFeed.RunAsync(live, profile => { lock (told) { told.Add(profile); } }, stop.Token,
                () => Volatile.Read(ref now)));
        }

        public void SetTime(long milliseconds) => Volatile.Write(ref now, milliseconds);

        public PitchProfile?[] Told
        {
            get
            {
                lock (told)
                {
                    return [.. told];
                }
            }
        }

        public async Task WaitForAsync(int count)
        {
            for (int waited = 0; Told.Length < count; waited += 20)
            {
                Assert.True(waited < 10_000, $"expected {count} announcements, got {Told.Length}");
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loop);
            stop.Dispose();
        }
    }

    private static void Feed(ListeningBuffer buffer, double seconds, long atMilliseconds)
    {
        buffer.Append([.. Enumerable.Repeat(0.4f, (int)(seconds * Rate))], atMilliseconds);
    }

    [Fact]
    public async Task ItSaysWhatItHears_OnceWhileItIsUnchanged_AndAgainWhenItChanges()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        var profiler = new FixedProfiler();
        Feed(buffer, 2, 1000);
        await using var run = new Run(buffer, profiler);
        run.SetTime(1100);

        await run.WaitForAsync(1);
        await Task.Delay(700, TestContext.Current.CancellationToken);          // three more measurements, and nothing has changed
        Assert.Single(run.Told);
        Assert.NotNull(run.Told[0]);

        profiler.Change();
        await run.WaitForAsync(2);

        Assert.NotEqual(run.Told[0]!.AsSpan().ToArray(), run.Told[1]!.AsSpan().ToArray());
    }

    [Fact]
    public async Task WhenTheMusicStops_ItSaysNoneOnce_AndThenSleepsOnTheAudio()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        Feed(buffer, 2, 1000);
        await using var run = new Run(buffer, new FixedProfiler());
        run.SetTime(1100);
        await run.WaitForAsync(1);

        run.SetTime(9000);                                      // seven seconds of nothing: the buffer is idle

        await run.WaitForAsync(2);
        Assert.Null(run.Told[1]);
        await Task.Delay(700, TestContext.Current.CancellationToken);
        Assert.Equal(2, run.Told.Length);                       // it did not say "none" again, and is now waiting on the audio, not a timer
    }

    [Fact]
    public async Task WhileNothingHasPlayed_ItSaysNothing_AndCanBeStopped()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        await using var run = new Run(buffer, new FixedProfiler());
        run.SetTime(5000);

        await Task.Delay(500, TestContext.Current.CancellationToken);

        Assert.Empty(run.Told);
    }

    [Fact]
    public async Task AStopThatNoWaitSees_StillEndsWithTheCancellation()
    {
        // A stop can land just as a wait ends, between two measurements. A token cancelled before the loop starts stands for that moment.
        var live = new LiveNotes(new ListeningBuffer(Rate, 15), new FixedProfiler(), windowSeconds: 1);
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LiveNotesFeed.RunAsync(live, _ => { }, stop.Token));
    }

    [Fact]
    public async Task WhenMusicComesBack_ItHearsItAgain()
    {
        var buffer = new ListeningBuffer(Rate, 15);
        await using var run = new Run(buffer, new FixedProfiler());
        run.SetTime(5000);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Empty(run.Told);

        Feed(buffer, 2, 5100);                                  // the first audible sound wakes the loop that was sleeping on it
        run.SetTime(5200);

        await run.WaitForAsync(1);
        Assert.NotNull(run.Told[0]);
    }
}
