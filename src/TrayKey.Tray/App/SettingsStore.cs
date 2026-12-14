// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrayKey.Audio;
using TrayKey.Tray.Hotkeys;
using TrayKey.Tray.Localization;

namespace TrayKey.Tray.App;

/// <summary>Keeps <see cref="TraySettings"/> in a local JSON file under %LOCALAPPDATA% (per user and machine, never synced or sent
/// anywhere), and never lets it be a reason to fail.</summary>
/// <remarks>
/// A missing, damaged or unreadable file means defaults, and so does one setting that cannot be read: each field is read on its own, so a
/// bad value costs that setting and nothing else. Enums are written by name, so reordering one never changes what a file means. Saving
/// writes a temporary file and moves it over the real one, so a crash cannot leave half a file.
/// </remarks>
internal sealed class SettingsStore(string filePath)
{
    // Relaxed escaping so a hotkey reads "Ctrl+Alt+K" in the file, not "Ctrl+Alt+K". The file is local
    // and never placed in a web page, which is what the default escaping guards against.
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static SettingsStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        DisplayText.AppName,
        "settings.json"));

    public TraySettings Load()
    {
        try
        {
            if (!File.Exists(filePath) || JsonNode.Parse(File.ReadAllText(filePath)) is not JsonObject file)
            {
                return new TraySettings();
            }

            // A field that changes meaning is migrated here, by the file's own Version (absent: 1).
            var defaults = new TraySettings();
            // A version that is there but unreadable is not a 1.0 file: it says nothing that would justify changing a choice.
            int version = file[nameof(TraySettings.Version)] is JsonValue stored
                ? (stored.TryGetValue(out int number) ? number : TraySettings.CurrentVersion)
                : 1;

            // Settings version 2 files were all written by the first release, which saved its default, Camelot, into every file: not a choice
            // anyone made, so they read as Musical, once. A version-3 file says what its owner chose, Camelot included.
            KeyNotationStyle notation = ReadEnum(file, nameof(TraySettings.Notation), defaults.Notation);
            if (version < 3 && notation == KeyNotationStyle.Camelot)
            {
                notation = KeyNotationStyle.Musical;
            }

            // The light's delay was one setting, 0 by default. A file without the automatic flag is from before it: a delay the person set stays, and
            // none (the default, and the choice of anyone who needed none) becomes Automatic, which is none for a wired output.
            int delay = ReadDelay(file, nameof(TraySettings.LightDelayMilliseconds));

            return new TraySettings
            {
                PanelPinned = Read(file, nameof(TraySettings.PanelPinned), defaults.PanelPinned),
                PinnedPlace = ReadPoint(file, nameof(TraySettings.PinnedPlace)),
                ShowPanelOnStart = Read(file, nameof(TraySettings.ShowPanelOnStart), defaults.ShowPanelOnStart),
                BpmRange = ReadEnum(file, nameof(TraySettings.BpmRange), defaults.BpmRange),
                Notation = notation,
                Accidentals = ReadEnum(file, nameof(TraySettings.Accidentals), defaults.Accidentals),
                Language = ReadLanguage(file),
                ShowCertainty = Read(file, nameof(TraySettings.ShowCertainty), defaults.ShowCertainty),
                ShowNotes = Read(file, nameof(TraySettings.ShowNotes), defaults.ShowNotes),
                AnimatePanel = Read(file, nameof(TraySettings.AnimatePanel), defaults.AnimatePanel),
                LightFollows = ReadEnum(file, nameof(TraySettings.LightFollows), defaults.LightFollows),
                LightDelayMilliseconds = delay,
                AutomaticLightDelay = Read(file, nameof(TraySettings.AutomaticLightDelay), fallback: delay == 0),
                PlaybackVolume = ReadVolume(file),
                CheckForUpdates = Read(file, nameof(TraySettings.CheckForUpdates), defaults.CheckForUpdates),
                LastUpdateCheck = ReadTime(file, nameof(TraySettings.LastUpdateCheck)),
                AnnouncedUpdateVersion = ReadText(file, nameof(TraySettings.AnnouncedUpdateVersion)),
                SkippedUpdateVersion = ReadText(file, nameof(TraySettings.SkippedUpdateVersion)),
                PendingUpdateVersion = ReadText(file, nameof(TraySettings.PendingUpdateVersion)),

                // A file that predates the flag means the app has run here before: no welcome for an upgrade.
                FirstRunDone = Read(file, nameof(TraySettings.FirstRunDone), fallback: true),
                PanelHotkey = ReadPanelHotkey(file, version),
                CopyHotkey = ReadHotkey(file, nameof(TraySettings.CopyHotkey)),
                OutputDevice = ReadDevice(file, nameof(TraySettings.OutputDevice)),
                InputDevice = ReadDevice(file, nameof(TraySettings.InputDevice)),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new TraySettings();
        }
    }

    public void Save(TraySettings settings)
    {
        string temporary = filePath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            var file = new JsonObject
            {
                [nameof(TraySettings.Version)] = TraySettings.CurrentVersion,
                [nameof(TraySettings.PanelPinned)] = settings.PanelPinned,
                [nameof(TraySettings.PinnedPlace)] = settings.PinnedPlace is { } place ? new JsonObject { ["X"] = place.X, ["Y"] = place.Y } : null,
                [nameof(TraySettings.ShowPanelOnStart)] = settings.ShowPanelOnStart,
                [nameof(TraySettings.BpmRange)] = settings.BpmRange.ToString(),
                [nameof(TraySettings.Notation)] = settings.Notation.ToString(),
                [nameof(TraySettings.Accidentals)] = settings.Accidentals.ToString(),
                [nameof(TraySettings.Language)] = settings.Language,
                [nameof(TraySettings.ShowCertainty)] = settings.ShowCertainty,
                [nameof(TraySettings.ShowNotes)] = settings.ShowNotes,
                [nameof(TraySettings.AnimatePanel)] = settings.AnimatePanel,
                [nameof(TraySettings.LightFollows)] = settings.LightFollows.ToString(),
                [nameof(TraySettings.LightDelayMilliseconds)] = settings.LightDelayMilliseconds,
                [nameof(TraySettings.AutomaticLightDelay)] = settings.AutomaticLightDelay,
                [nameof(TraySettings.PlaybackVolume)] = settings.PlaybackVolume,
                [nameof(TraySettings.CheckForUpdates)] = settings.CheckForUpdates,
                [nameof(TraySettings.LastUpdateCheck)] = settings.LastUpdateCheck?.ToString("O", CultureInfo.InvariantCulture),
                [nameof(TraySettings.AnnouncedUpdateVersion)] = settings.AnnouncedUpdateVersion,
                [nameof(TraySettings.SkippedUpdateVersion)] = settings.SkippedUpdateVersion,
                [nameof(TraySettings.PendingUpdateVersion)] = settings.PendingUpdateVersion,
                [nameof(TraySettings.FirstRunDone)] = settings.FirstRunDone,
                [nameof(TraySettings.PanelHotkey)] = settings.PanelHotkey?.ToString(),
                [nameof(TraySettings.CopyHotkey)] = settings.CopyHotkey?.ToString(),
                [nameof(TraySettings.OutputDevice)] = DeviceNode(settings.OutputDevice),
                [nameof(TraySettings.InputDevice)] = DeviceNode(settings.InputDevice),
            };

            File.WriteAllText(temporary, file.ToJsonString(Indented));
            File.Move(temporary, filePath, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Not being able to remember a preference is not worth interrupting anyone over.
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A stray .tmp is harmless; the next save overwrites it.
            }
        }
    }

    /// <summary>The song's volume, 0 to 100; a file without it, or with a number outside that, plays at full volume.</summary>
    private static int ReadVolume(JsonObject file) =>
        file[nameof(TraySettings.PlaybackVolume)] is JsonValue stored && stored.TryGetValue(out int percent) && percent is >= 0 and <= 100
            ? percent
            : new TraySettings().PlaybackVolume;

    /// <summary>A moment written as round-trip text; anything else (missing, not text, not a date) is no moment.</summary>
    private static DateTimeOffset? ReadTime(JsonObject file, string name) =>
        file[name] is JsonValue value && value.TryGetValue(out string? text)
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset moment)
            ? moment
            : null;

    /// <summary>Text, or <c>null</c> when it is missing, empty or not text.</summary>
    private static string? ReadText(JsonObject file, string name) =>
        file[name] is JsonValue value && value.TryGetValue(out string? text) && !string.IsNullOrEmpty(text) ? text : null;

    private static bool Read(JsonObject file, string name, bool fallback) =>
        file[name] is JsonValue value && value.TryGetValue(out bool result) ? result : fallback;

    /// <summary>The light's delay: a whole number held to the steps of 50 between 0 and 300 (a file edited by hand may say anything);
    /// anything that is not a number is none.</summary>
    private static int ReadDelay(JsonObject file, string name) =>
        file[name] is JsonValue value && value.TryGetValue(out double milliseconds) && double.IsFinite(milliseconds)
            ? Math.Clamp((int)Math.Round(milliseconds / TraySettings.LightDelayStep, MidpointRounding.AwayFromZero) * TraySettings.LightDelayStep,
                0, TraySettings.LightDelayMaximum)
            : 0;

    /// <summary>The chosen language's tag if it is one the app has, in the case it writes it; anything else (absent, a number, a language
    /// not offered) follows Windows.</summary>
    private static string? ReadLanguage(JsonObject file) =>
        file[nameof(TraySettings.Language)] is JsonValue value && value.TryGetValue(out string? tag) ? UiLanguage.FromTag(tag)?.Tag : null;

    private static T ReadEnum<T>(JsonObject file, string name, T fallback)
        where T : struct, Enum =>
        file[name] is JsonValue value && value.TryGetValue(out string? text) && Enum.TryParse(text, out T result) && Enum.IsDefined(result)
            ? result
            : fallback;

    /// <summary>The panel's hotkey has had a default since settings version 4. A combination that reads is kept at any version; a version-4 file
    /// that says <c>null</c> has had it removed by the person and stays removed. Anything else (no entry, an older file's <c>null</c>,
    /// which only meant none had been set, or a value that cannot be read) is the default, once.</summary>
    private static Hotkey? ReadPanelHotkey(JsonObject file, int version)
    {
        const string Name = nameof(TraySettings.PanelHotkey);
        if (ReadHotkey(file, Name) is { } chosen)
        {
            return chosen;
        }

        return version >= 4 && file.TryGetPropertyValue(Name, out JsonNode? stored) && stored is null
            ? null
            : TraySettings.DefaultPanelHotkey;
    }

    /// <summary>A place written as <c>{ "X": 100, "Y": 200 }</c>; anything else (missing, not an object, not two whole numbers) is no
    /// place.</summary>
    private static Point? ReadPoint(JsonObject file, string name) =>
        file[name] is JsonObject place
        && place["X"] is JsonValue x && x.TryGetValue(out int left)
        && place["Y"] is JsonValue y && y.TryGetValue(out int top)
            ? new Point(left, top)
            : null;

    /// <summary>A device written as <c>{ "Id": "...", "Name": "..." }</c>; anything else (missing, not an object, an ID or a name that is not
    /// text) follows Windows' default.</summary>
    private static AudioDevice? ReadDevice(JsonObject file, string name) =>
        file[name] is JsonObject device
        && device["Id"] is JsonValue id && id.TryGetValue(out string? identifier) && !string.IsNullOrEmpty(identifier)
        && device["Name"] is JsonValue label && label.TryGetValue(out string? text)
            ? new AudioDevice(identifier, text)
            : null;

    private static JsonObject? DeviceNode(AudioDevice? device) =>
        device is null ? null : new JsonObject { ["Id"] = device.Id, ["Name"] = device.Name };

    private static Hotkey? ReadHotkey(JsonObject file, string name) =>
        file[name] is JsonValue value && value.TryGetValue(out string? text) && Hotkey.TryParse(text, out Hotkey hotkey)
            ? hotkey
            : null;
}
