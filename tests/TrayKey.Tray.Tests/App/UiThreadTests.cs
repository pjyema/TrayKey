// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// An update posted to the UI thread by the listening thread must be in the person's language, not the one the listening thread started under.
/// <c>Control.BeginInvoke</c> runs its callback inside the caller's captured execution context, and the thread's UI culture is part of it:
/// a loop started while the app was in English, then a switch to Spanish in Settings, left every reading, certainty line and key name
/// the loop posted in English (found in a beta), while Settings, the menu and <c>ApplyText</c>, which run on the UI thread itself, were in Spanish.
/// </summary>
[Collection(WindowsCollection.Name)]
public class UiThreadTests
{
    [Fact]
    public async Task APostFromAThreadThatStartedInEnglish_RunsInTheLanguageTheUiThreadHasNow()
    {
        using var form = new Form();
        _ = form.Handle;
        string? seen = null;
        var go = new TaskCompletionSource();

        Task poster;
        using (LanguageScope.Use(UiLanguage.English))
        {
            // The listening loop: started now, so it carries the English context for as long as it lives.
            poster = Task.Run(async () =>
            {
                await go.Task;
                UiThread.Post(form, () => seen = UiLanguage.Current.Tag);
            }, TestContext.Current.CancellationToken);
        }

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            // The person chose Spanish in Settings on the UI thread; the loop is still running.
            go.SetResult();
            Pump(() => seen is not null);

            Assert.Equal("es", seen);
        }

        await poster;
    }

    [Fact]
    public void APostToADisposedWindow_IsDroppedWithoutAnError()
    {
        var form = new Form();
        _ = form.Handle;
        form.Dispose();
        bool ran = false;

        UiThread.Post(form, () => ran = true);
        Pump(() => false, milliseconds: 100);

        Assert.False(ran);
    }

    /// <summary>
    /// The bug returns the first time someone posts to the UI thread with a bare <c>BeginInvoke</c>, so the tray has one way to do it. (The theme
    /// follower's recolouring says no words, so it is the one place left.)
    /// </summary>
    [Fact]
    public void NothingPostsToTheUiThreadButUiThread()
    {
        string src = Path.Combine(ResourcesTests.RepositoryRoot(), "src", "TrayKey.Tray");
        string[] allowed = ["UiThread.cs", "WindowsTheme.cs"];

        string[] offenders =
        [
            .. Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    && !allowed.Contains(Path.GetFileName(file)))
                .Where(file => File.ReadAllText(file).Contains(".BeginInvoke(", StringComparison.Ordinal))
                .Select(file => Path.GetRelativePath(src, file)),
        ];

        Assert.Empty(offenders);
    }
    private static void Pump(Func<bool> done, int milliseconds = 5000)
    {
        DateTime stop = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (!done() && DateTime.UtcNow < stop)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }
}
