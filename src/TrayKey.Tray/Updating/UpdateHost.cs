// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using TrayKey.Core.Updates;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.Updating;

/// <summary>The prompt the update controller talks to, and the one update window the app keeps: made when it is first needed, brought forward when
/// it is needed again (there is never a second), and gone when it is closed, with nothing held on to. The controller subscribes to this once and
/// for good, which a window that comes and goes could not be; what the person chooses in the window reaches it through <see cref="Chosen"/>.
/// The two results of an update that was started in an earlier run are told as toasts, since there is no window to show them in.
/// <para>Closing the window while the download runs cancels it, and the cancelled download then reports back as if the person had not just
/// closed the window: that report is swallowed, so the window does not open again by itself.</para></summary>
internal sealed class UpdateHost : IUpdatePrompt, IDisposable
{
    private readonly string currentVersion;
    private readonly Action<string> announce;
    private readonly Action<UpdateWindow>? placeForTest;
    private UpdateWindow? window;
    private bool abandoned;

    /// <param name="currentVersion">The version that runs, for the window to say what the person has.</param>
    /// <param name="announce">Shows a short message, the way the app's toasts are shown.</param>
    /// <param name="placeForTest">A test's chance to put a new window off screen before it is shown.</param>
    public UpdateHost(string currentVersion, Action<string> announce, Action<UpdateWindow>? placeForTest = null)
    {
        this.currentVersion = currentVersion;
        this.announce = announce;
        this.placeForTest = placeForTest;
    }

    public event EventHandler<UpdateChoice>? Chosen;

    public bool IsOpen => window is not null;

    /// <summary>The window, for the tests; <c>null</c> while there is none.</summary>
    internal UpdateWindow? Window => window;

    public void Offer(ReleaseInfo release, bool canInstall)
    {
        if (EndsSwallowed())
        {
            return;
        }

        Show(open => open.ShowOffer(release, canInstall), bringForward: true);
    }

    public void Downloading(DownloadProgress progress)
    {
        if (!abandoned)
        {
            Show(open => open.ShowDownloading(progress), bringForward: false);
        }
    }

    public void Verifying()
    {
        if (!abandoned)
        {
            Show(open => open.ShowVerifying(), bringForward: false);
        }
    }

    public void Closing()
    {
        if (!abandoned)
        {
            Show(open => open.ShowClosing(), bringForward: false);
        }
    }

    public void Failed(UpdateFailure failure, ReleaseInfo release)
    {
        if (EndsSwallowed())
        {
            return;
        }

        Show(open => open.ShowFailed(failure, release), bringForward: true);
    }

    public void Updated(string version) => announce(Words.Format(Strings.Toast_Updated, version));

    public void DidNotInstall(string version) => announce(Words.Format(Strings.Toast_UpdateDidNotInstall, version));

    /// <summary>Brings the window up to date with the language the app speaks now.</summary>
    public void ApplyText() => window?.ApplyText();

    public void Dispose()
    {
        window?.Dispose();
        window = null;
    }

    /// <summary>Whether a way the update ended is the answer to a close the person made themselves: the download they cancelled by closing the
    /// window. Each way an update ends comes once, so the first one clears it.</summary>
    private bool EndsSwallowed()
    {
        bool swallowed = abandoned;
        abandoned = false;
        return swallowed;
    }

    /// <summary>Makes the window if there is none and sets it to what is being told. It is brought forward only when what it shows is news to
    /// the person (an offer, a failure): a download reports every percent, and a window that took the focus for each would be taking it from
    /// whatever else the person went on to do.</summary>
    private void Show(Action<UpdateWindow> set, bool bringForward)
    {
        if (window is null)
        {
            window = Make();
            set(window);
            placeForTest?.Invoke(window);
            window.Show();
            window.Activate();
            return;
        }

        set(window);
        if (bringForward)
        {
            if (window.WindowState == FormWindowState.Minimized)
            {
                window.WindowState = FormWindowState.Normal;
            }

            window.Activate();
        }
    }

    private UpdateWindow Make()
    {
        var created = new UpdateWindow(currentVersion);
        created.Chosen += (_, choice) => Chosen?.Invoke(this, choice);
        created.FormClosing += (_, _) => abandoned = created.Stage == UpdateStage.Downloading;
        created.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(window, created))
            {
                window = null;
            }

            created.Dispose();
        };
        return created;
    }
}
