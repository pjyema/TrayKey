// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics;
using TrayKey.Audio;

namespace TrayKey.Tests;

/// <summary>The watcher against Windows' own media-session service, which needs no player and no audio device: a machine that has none of
/// the service skips what needs it. The projections of the sessions cannot be disposed, so the garbage collector finalizes them, and an
/// exception thrown there ends the process: a crash of the test host is what these tests are there to show.</summary>
public class MediaSessionWatcherTests
{
    private const string StressVariable = "TRAYKEY_WINRT_STRESS";

    [Fact]
    public void ADisposedWatcherThatNeverStarted_IsHarmless()
    {
        var watcher = new MediaSessionWatcher();

        watcher.Dispose();
        watcher.Dispose();
    }

    [Fact]
    public async Task AServiceThatNeverAnswers_IsAskedThreeTimes_ThenGivenUpOn()
    {
        int asked = 0;
        using var watcher = new MediaSessionWatcher(() =>
        {
            asked++;
            throw new InvalidOperationException("no service");
        }, TimeSpan.Zero);

        Assert.False(await watcher.StartAsync());
        Assert.Equal(3, asked);
    }

    [Fact]
    public async Task AServiceThatFailsTwiceAndThenAnswers_IsFollowed()
    {
        int asked = 0;
        using var watcher = new MediaSessionWatcher(() =>
        {
            if (++asked < 3)
            {
                throw new InvalidOperationException("not yet");
            }

            return Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
        }, TimeSpan.Zero);

        Assert.SkipUnless(await watcher.StartAsync(), "No media-session service here.");
        Assert.Equal(3, asked);
    }

    [Fact]
    public void OnlyTheWatchersOneMethod_AsksAPlayerForItsPlayback()
    {
        // GetPlaybackInfo and GetTimelineProperties read an object Windows may be replacing on another thread; a call that meets the update
        // corrupts the heap. It is made in one method, which only SessionPlayback reaches.
        string[] calls =
        [
            .. Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories)
                .SelectMany(path => File.ReadLines(path)
                    .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                    .Where(line => line.Contains(".GetPlaybackInfo(", StringComparison.Ordinal)
                        || line.Contains(".GetTimelineProperties(", StringComparison.Ordinal))
                    .Select(_ => Path.GetFileName(path))),
        ];

        Assert.Equal(["MediaSessionWatcher.cs"], calls);
    }

    private static string Root()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "TrayKey.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (TrayKey.slnx) is above the test's folder.");
    }

    [Fact]
    public void APlayerListedButNotSubscribedTo_IsNotAllSubscribed()
    {
        // Spotify listed while it still starts: the list changed, but its events were never subscribed to.
        Assert.False(MediaSessionWatcher.AllSubscribed(["Spotify.exe"], new HashSet<string>()));
        Assert.False(MediaSessionWatcher.AllSubscribed(["Chrome", "Spotify.exe"], new HashSet<string> { "Chrome" }));
    }

    [Fact]
    public void EveryListedPlayerSubscribedTo_IsAllSubscribed_WhateverElseWasLeft()
    {
        Assert.True(MediaSessionWatcher.AllSubscribed(["Spotify.exe"], new HashSet<string> { "Spotify.exe", "Gone.exe" }));
        Assert.True(MediaSessionWatcher.AllSubscribed([], new HashSet<string>()));
    }

    [Fact]
    public async Task Disposing_twice_returns_at_once()
    {
        var watcher = new MediaSessionWatcher();
        Assert.SkipUnless(await watcher.StartAsync(), "No media-session service here.");

        watcher.Dispose();
        var second = Stopwatch.StartNew();
        watcher.Dispose();

        Assert.True(second.Elapsed < TimeSpan.FromMilliseconds(500), $"The second Dispose took {second.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public async Task Starting_and_disposing_with_forced_collections_survives()
    {
        int rounds = Environment.GetEnvironmentVariable(StressVariable) == "1" ? 3000 : 50;
        for (int round = 0; round < rounds; round++)
        {
            var watcher = new MediaSessionWatcher();
            Assert.SkipUnless(await watcher.StartAsync(), $"No media-session service here (round {round}).");

            // Different lengths, so a refresh is cut off at different places by the dispose. Every tenth round lasts past the wait before a
            // silent session is asked, so the object that call returns is finalized too.
            await Task.Delay(round % 10 == 9 ? 350 : round % 7 * 5, TestContext.Current.CancellationToken);
            watcher.Dispose();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
        }
    }
}
