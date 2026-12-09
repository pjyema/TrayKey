// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.App;

/// <summary>The app's own icon, for a window's title bar and its taskbar button.</summary>
internal static class AppIcon
{
    /// <summary>The name the icon file is embedded under.</summary>
    internal const string ResourceName = "TrayKey.ico";

    /// <summary>
    /// The icon with every image in the file, or <c>null</c> if Windows cannot read it. The caller disposes it.
    /// </summary>
    /// <remarks>
    /// <c>Icon.ExtractAssociatedIcon</c> returns one image, the shell's large (32 px) icon, which a title bar then shrinks for its 16 px slot, so
    /// the hand-drawn small images never reached it. An <see cref="Icon"/> made from the file's own bytes keeps them all, and the form picks the
    /// size that fits its title bar and the display's scale.
    /// </remarks>
    public static Icon? Load()
    {
        try
        {
            using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName);
            if (stream is not null)
            {
                return new Icon(stream);
            }

            return Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException)
        {
            return null;
        }
    }
}
