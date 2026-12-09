// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>
/// Every test that builds a window that follows Windows' theme (an InfoPanel or a SettingsWindow), or that changes the
/// theme, belongs here. They share two pieces of process-wide state: the forced theme (<c>WindowsTheme.ForcedDark</c>,
/// which the theme tests flip while other windows are being built and read it) and the list of windows following the
/// theme (<c>WindowsTheme.Changed</c>, whose add and remove are not atomic, so windows made and disposed on two threads at
/// once can lose each other's subscription and never hear the change). Run in parallel, a window would take up another
/// test's forced theme or never follow its own. The collection runs alone, one class after another, once the parallel
/// tests are done.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WindowsCollection
{
    public const string Name = "Windows";
}
