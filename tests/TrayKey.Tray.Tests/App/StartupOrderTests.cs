// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// The first start after an update reports how it came out and clears the pending version through <c>ApplySettings</c>, which reaches the
/// welcome, the panel and the listener. Starting the update checks before those exist crashed that start with a null reference (found in a
/// beta). The constructor needs a sound card and a screen, so what is held here is the order itself, read from the source.
/// </summary>
public class StartupOrderTests
{
    [Fact]
    public void TheUpdateChecksStart_AfterEveryPartApplySettingsReaches()
    {
        string source = File.ReadAllText(Path.Combine(
            ResourcesTests.RepositoryRoot(), "src", "TrayKey.Tray", "App", "TrayApplicationContext.cs"));

        int start = source.IndexOf("StartUpdateChecks();", StringComparison.Ordinal);
        Assert.True(start >= 0, "the constructor no longer starts the update checks");
        Assert.Equal(start, source.LastIndexOf("StartUpdateChecks();", StringComparison.Ordinal));

        string[] parts = ["welcome = new WelcomeHost(", "panel.VisibleChanged +=", "power = new PowerEvents(", "hotkeys.Register(settings);"];
        foreach (string part in parts)
        {
            int made = source.IndexOf(part, StringComparison.Ordinal);
            Assert.True(made >= 0, $"{part} is gone from the constructor: update this test");
            Assert.True(made < start, $"StartUpdateChecks() must come after {part}");
        }
    }
}
