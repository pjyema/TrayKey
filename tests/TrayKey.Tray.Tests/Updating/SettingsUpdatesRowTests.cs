// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Settings' <i>Check for updates automatically</i>: a row only when the update component is installed, on by default, and a change that
/// changes only itself.</summary>
[Collection(WindowsCollection.Name)]
public sealed class SettingsUpdatesRowTests
{
    private static SettingsWindow Window(TraySettings settings, bool offersUpdates) =>
        new(settings, startWithWindows: false, (_, _) => null, offersUpdates: offersUpdates);

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => Descendants(child).Prepend(child));

    private static bool HasRow(SettingsWindow window) =>
        Descendants(window).OfType<Label>().Any(label => label.Text == "Check for updates automatically");

    private static ToggleSwitch Toggle(SettingsWindow window) => Descendants(window).OfType<SettingRow>()
        .Single(row => row.LabelText == "Check for updates automatically").Control as ToggleSwitch ?? throw new InvalidOperationException();

    [Fact]
    public void WithoutTheComponent_ThereIsNoRow()
    {
        using SettingsWindow window = Window(new TraySettings(), offersUpdates: false);

        Assert.False(HasRow(window));
        Assert.DoesNotContain(Descendants(window).OfType<Label>(), label => label.Text.Contains("GitHub", StringComparison.Ordinal));
    }

    [Fact]
    public void WithIt_TheRowIsOnByDefault_AndItsNoteSaysWhatIsSent()
    {
        using SettingsWindow window = Window(new TraySettings(), offersUpdates: true);

        Assert.True(HasRow(window));
        Assert.True(Toggle(window).Checked);
        Assert.Contains(
            Descendants(window).OfType<Label>(), label => label.Text.Contains("only this app's name and version", StringComparison.Ordinal));
    }

    [Fact]
    public void TheRow_ShowsWhatIsSet_AndTurningItOffRaisesAChangeThatChangesOnlyIt()
    {
        using SettingsWindow window = Window(new TraySettings { CheckForUpdates = false }, offersUpdates: true);
        var changes = new List<Func<TraySettings, TraySettings>>();
        window.Changed += (_, change) => changes.Add(change);
        Assert.False(Toggle(window).Checked);

        Toggle(window).Checked = true;

        Func<TraySettings, TraySettings> only = Assert.Single(changes);
        var latest = new TraySettings { CheckForUpdates = false, ShowNotes = false, AnnouncedUpdateVersion = "1.5.0" };
        Assert.Equal(latest with { CheckForUpdates = true }, only(latest));
    }

    [Fact]
    public void SyncFrom_MovesTheRow_AndRaisesNothing()
    {
        using SettingsWindow window = Window(new TraySettings(), offersUpdates: true);
        var changes = new List<Func<TraySettings, TraySettings>>();
        window.Changed += (_, change) => changes.Add(change);

        window.SyncFrom(new TraySettings { CheckForUpdates = false }, startWithWindows: false);

        Assert.False(Toggle(window).Checked);
        Assert.Empty(changes);
    }

    [Fact]
    public void InSpanish_TheRowSpeaksIt()
    {
        using SettingsWindow window = Window(new TraySettings(), offersUpdates: true);

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            window.ApplyText();

            Assert.Contains(Descendants(window).OfType<Label>(), label => label.Text == "Buscar actualizaciones automáticamente");
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void RestoreDefaults_TurnsTheCheckBackOn_OnlyWhenTheRowIsThere(bool offersUpdates, bool expectedOn)
    {
        using SettingsWindow window = Window(new TraySettings { CheckForUpdates = false }, offersUpdates);
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(-32000, -32000);
        window.ShowInTaskbar = false;
        window.Opacity = 0;
        window.ConfirmRestore = _ => true;
        window.Show();      // a button that is not shown cannot be clicked
        TraySettings current = new() { CheckForUpdates = false };
        window.Changed += (_, change) => current = change(current);

        TextWalk.Descendants(window).OfType<FluentButton>().Single(button => button.Text == "Restore defaults").PerformClick();

        Assert.Equal(expectedOn, current.CheckForUpdates);
    }
}
