// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>Settings offers Uninstall only where the installer's uninstall program sits beside the app.</summary>
public class UninstallerTests
{
    [Fact]
    public void Finds_the_uninstaller_beside_an_installed_copy()
    {
        string folder = Directory.CreateTempSubdirectory("kft-uninstall").FullName;
        try
        {
            string path = Path.Combine(folder, "unins000.exe");
            File.WriteAllBytes(path, []);

            Assert.Equal(path, Uninstaller.Find(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Finds_none_in_an_unpacked_copy()
    {
        string folder = Directory.CreateTempSubdirectory("kft-uninstall").FullName;
        try
        {
            Assert.Null(Uninstaller.Find(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
