// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Reflection;
using System.Runtime.Loader;
using TrayKey.Core.Updates;

namespace TrayKey.Tray.Updating;

/// <summary>The optional update checker and downloader, found beside the app. The tray does not reference <c>TrayKey.Updates</c>: it loads the DLL
/// by its full path from the app's own folder, only if the file is there, and talks to it through Core's <see cref="IUpdateChecker"/> and
/// <see cref="IUpdateDownloader"/>. A copy without the file
/// (the portable ZIP, or an install that left the box unticked) therefore has no update menu item, no setting and no network code to run.
/// Nothing here touches the network: loading an assembly makes no connection, and neither the checker nor the downloader does anything until
/// it is asked.</summary>
internal static class UpdateComponent
{
    /// <summary>The file the installer puts beside the exe when the person ticks the box.</summary>
    public const string FileName = "TrayKey.Updates.dll";

    private const string ExpectedAssembly = "TrayKey.Updates";

    private const string CheckerType = "TrayKey.Updates.UpdateChecker";

    private const string DownloaderType = "TrayKey.Updates.UpdateDownloader";

    /// <summary>The checker from <paramref name="folder"/>, or <c>null</c> when the file is not there or is not what it should be (the reason goes to
    /// <paramref name="log"/>). A damaged or foreign file is no checker rather than a crash at start.</summary>
    public static IUpdateChecker? TryLoad(string folder, Action<string> log) =>
        TryMake<IUpdateChecker>(folder, CheckerType, "update checker", [], log);

    /// <summary>The downloader from <paramref name="folder"/>, which has the running app's <paramref name="currentVersion"/> for its
    /// <c>User-Agent</c>, or <c>null</c> when there is none: a component from before downloading existed is a checker only, and the app then
    /// announces a newer version and opens its page, as it always did.</summary>
    public static IUpdateDownloader? TryLoadDownloader(string folder, string currentVersion, Action<string> log) =>
        TryMake<IUpdateDownloader>(folder, DownloaderType, "update downloader", [currentVersion], log);

    private static T? TryMake<T>(string folder, string typeName, string what, object[] arguments, Action<string> log)
        where T : class
    {
        string path = Path.Combine(folder, FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            if (AssemblyName.GetAssemblyName(path).Name != ExpectedAssembly)
            {
                log($"{FileName} is not the update component; ignored");
                return null;
            }

            Assembly assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            if (assembly.GetType(typeName) is not { } type || !typeof(T).IsAssignableFrom(type)
                || Activator.CreateInstance(type, arguments) is not T made)
            {
                log($"{FileName} has no {what}; ignored");
                return null;
            }

            return made;
        }
        catch (Exception exception) when (exception is BadImageFormatException or FileLoadException or FileNotFoundException or TypeLoadException
            or MissingMethodException or TargetInvocationException or IOException or UnauthorizedAccessException or ArgumentException
            or InvalidCastException or NotSupportedException or InvalidOperationException)
        {
            log($"{FileName} could not be loaded ({exception.GetType().Name}); ignored");
            return null;
        }
    }
}
