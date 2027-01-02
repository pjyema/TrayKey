// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics.CodeAnalysis;
using TrayKey.Core.Chords;

namespace TrayKey.KeyDetection;

/// <summary>
/// Finds the <c>models/</c> directory at runtime, and loads only the files <see cref="KnownModels"/> pins. Model files are fetched, not committed
/// or bundled, so their place differs between a checkout (repo root) and a published build (beside the executable); resolving that here keeps
/// the difference out of every caller. No other folder is searched, so a file planted in a parent of the app's folder is never picked up.
/// </summary>
public static class ModelLocator
{
    /// <summary>Overrides the search entirely. Useful for tests and unusual installs.</summary>
    public const string DirectoryEnvironmentVariable = "TRAYKEY_MODELS";

    /// <summary>TrayKey's own key networks, one file: what the app listens with when this copy has it.</summary>
    public const string TrayKeyModelFileName = "traykey-key.onnx";

    /// <summary>S-KEY's network, for comparing detectors in a source checkout: the app never listens with it and no release carries it.</summary>
    public const string SKeyModelFileName = "skey.onnx";
    public const string SKeyLabelsFileName = "skey-keys.json";

    /// <summary>madmom's key network: what the app listens with when TrayKey's own networks are missing.</summary>
    public const string MadmomModelFileName = "madmom-key.onnx";
    public const string MadmomLabelsFileName = "madmom-key-keys.json";

    public const string BeatModelFileName = "madmom-beats.json";

    /// <summary>TrayKey's own chord network: optional too, two files beside the key's.</summary>
    public const string ChordNetworkFileName = "traykey-chords.onnx";
    public const string ChordCrfFileName = "traykey-chords-crf.json";

    /// <summary>madmom's chord network, for comparing in a source checkout: the app never reads chords with it and no release carries it.</summary>
    public const string MadmomChordFrontEndFileName = "madmom-chords-frontend.onnx";
    public const string MadmomChordNetworkFileName = "madmom-chords.onnx";
    public const string MadmomChordCrfFileName = "madmom-chords-crf.json";

    /// <summary>The file that marks the root of a source checkout, whose <c>models/</c> folder a development build uses.</summary>
    public const string SolutionFileName = "TrayKey.slnx";

    public static string? FindDirectory() =>
        FindDirectory(Environment.GetEnvironmentVariable(DirectoryEnvironmentVariable), AppContext.BaseDirectory);

    /// <summary>
    /// The folder the models are read from: the environment override if it names a folder; else <c>models</c> beside the executable (a published
    /// build); else the <c>models</c> folder of the source checkout the executable was built in, which is the nearest parent that holds
    /// <see cref="SolutionFileName"/>. A folder with no key model is not one.
    /// </summary>
    internal static string? FindDirectory(string? fromEnvironment, string baseDirectory)
    {
        if (!string.IsNullOrWhiteSpace(fromEnvironment) && Directory.Exists(fromEnvironment))
        {
            return fromEnvironment;
        }

        string beside = Path.Combine(baseDirectory, "models");
        if (HoldsAKeyModel(beside))
        {
            return beside;
        }

        for (var directory = new DirectoryInfo(baseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
            {
                string checkout = Path.Combine(directory.FullName, "models");
                return HoldsAKeyModel(checkout) ? checkout : null;
            }
        }

        return null;
    }

    private static bool HoldsAKeyModel(string directory) =>
        new[] { TrayKeyModelFileName, MadmomModelFileName, SKeyModelFileName }.Any(name => File.Exists(Path.Combine(directory, name)));

    /// <summary>Whether a file is where TrayKey's own key model belongs, the pinned one or not: a copy that has one and cannot use it is broken, and
    /// one that has none only listens with madmom's.</summary>
    public static bool HasTrayKeyModelFile() => HasTrayKeyModelFile(FindDirectory());

    /// <summary>The same, in a given models directory (<c>null</c>: none was found).</summary>
    internal static bool HasTrayKeyModelFile(string? directory) =>
        directory is not null && File.Exists(Path.Combine(directory, TrayKeyModelFileName));

    /// <summary>Creates the detector of TrayKey's own networks if the model is present and is the one pinned. It is optional: without it the app
    /// runs madmom's network, an expected state reported in <paramref name="reason"/>, not an error.</summary>
    public static TrayKeyOnnxKeyDetector? TryCreateTrayKeyDetector(out string reason) =>
        TryCreateTrayKeyDetector(FindDirectory(), out reason);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static TrayKeyOnnxKeyDetector? TryCreateTrayKeyDetector(string? directory, out string reason)
    {
        if (directory is null)
        {
            reason = "No models directory was found. Run models/fetch-models.ps1.";
            return null;
        }

        string modelPath = Path.Combine(directory, TrayKeyModelFileName);
        if (!File.Exists(modelPath))
        {
            reason = $"No {TrayKeyModelFileName} in '{directory}'. Run models/fetch-models.ps1.";
            return null;
        }

        if (!KnownModels.TryRead(modelPath, out byte[]? model, out reason) || !OnnxRuntimeSetup.TryLoadRuntime(out reason))
        {
            return null;
        }

        return new TrayKeyOnnxKeyDetector(model);
    }

    /// <summary>Creates an S-KEY detector if its model files are present and are the ones pinned; otherwise <c>null</c>, with the reason.</summary>
    public static SKeyOnnxKeyDetector? TryCreateSKeyDetector(out string reason) =>
        TryCreateSKeyDetector(FindDirectory(), out reason);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static SKeyOnnxKeyDetector? TryCreateSKeyDetector(string? directory, out string reason)
    {
        if (directory is null)
        {
            reason = $"No models directory containing {SKeyModelFileName} was found. " +
                     "Run models/fetch-models.ps1.";
            return null;
        }

        // FindDirectory honours the environment override without inspecting it, so the model may
        // still be absent here. Report that as "not available" rather than letting the detector's
        // constructor throw - a missing optional model is an expected state, not a failure.
        string modelPath = Path.Combine(directory, SKeyModelFileName);
        if (!File.Exists(modelPath))
        {
            reason = $"No {SKeyModelFileName} in '{directory}'. Run models/fetch-models.ps1.";
            return null;
        }

        string labelsPath = Path.Combine(directory, SKeyLabelsFileName);
        if (!File.Exists(labelsPath))
        {
            reason = $"Found {SKeyModelFileName} in '{directory}' but no {SKeyLabelsFileName}. " +
                     "Re-run models/fetch-models.ps1 so the class-order mapping is available.";
            return null;
        }

        // The bytes that were hashed are the ones loaded: reading the file again for the session would trust a file that may have changed.
        if (!KnownModels.TryRead(modelPath, out byte[]? model, out reason) || !KnownModels.TryRead(labelsPath, out byte[]? labels, out reason)
            || !OnnxRuntimeSetup.TryLoadRuntime(out reason))
        {
            return null;
        }

        return new SKeyOnnxKeyDetector(model, labels, SKeyLabelsFileName);
    }

    /// <summary>Creates madmom's key detector if its files are there. It is optional: the app needs it only without TrayKey's own networks, so its
    /// absence is an expected state reported in <paramref name="reason"/>, not an error.</summary>
    public static MadmomOnnxKeyDetector? TryCreateMadmomDetector(out string reason) =>
        TryCreateMadmomDetector(FindDirectory(), out reason);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static MadmomOnnxKeyDetector? TryCreateMadmomDetector(string? directory, out string reason)
    {
        if (directory is null)
        {
            reason = "No models directory was found. Run models/fetch-models.ps1.";
            return null;
        }

        string modelPath = Path.Combine(directory, MadmomModelFileName);
        string labelsPath = Path.Combine(directory, MadmomLabelsFileName);
        if (!File.Exists(modelPath) || !File.Exists(labelsPath))
        {
            reason = $"No {MadmomModelFileName} and {MadmomLabelsFileName} in '{directory}'. Run models/fetch-models.ps1.";
            return null;
        }

        if (!KnownModels.TryRead(modelPath, out byte[]? model, out reason) || !KnownModels.TryRead(labelsPath, out byte[]? labels, out reason)
            || !OnnxRuntimeSetup.TryLoadRuntime(out reason))
        {
            return null;
        }

        return new MadmomOnnxKeyDetector(model, labels, MadmomLabelsFileName);
    }

    /// <summary>Finds madmom's beat model beside the key's files (one JSON file) and checks it is the pinned one. It is optional: without it the
    /// light follows the energy and the peaks and finds no beat, an expected state reported in <paramref name="reason"/>, not an error. To
    /// load the model use <see cref="TryReadBeatModel(out string, out string)"/>, which does not open the file a second time.</summary>
    public static string? TryFindBeatModel(out string reason) =>
        TryFindBeatModel(FindDirectory(), out reason);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static string? TryFindBeatModel(string? directory, out string reason) =>
        TryReadBeatModelFile(directory, out string path, out _, out reason) ? path : null;

    /// <summary>The beat model's text, read once and checked against its pin: what a caller parses is what was checked. When it is not found or
    /// is not the pinned file, false, and <paramref name="reason"/> says why.</summary>
    public static bool TryReadBeatModel(out string json, out string reason) =>
        TryReadBeatModel(FindDirectory(), out json, out reason);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static bool TryReadBeatModel(string? directory, out string json, out string reason)
    {
        bool read = TryReadBeatModelFile(directory, out _, out byte[]? content, out reason);
        json = read ? KnownModels.Text(content!) : string.Empty;
        return read;
    }

    /// <summary>Whether the two chord model files are both there: a look at the folder, not a read, so a menu can ask it at every start. This
    /// is how the app knows the song analyser was left out of the install (setup's component, <c>installer/TrayKey.iss</c>); a file that is
    /// there but wrong is still the rarer case <see cref="TryReadChordModel(out ChordModelData?, out string)"/> reports.</summary>
    public static bool HasChordModelFiles() => HasChordModelFiles(FindDirectory());

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static bool HasChordModelFiles(string? directory) =>
        directory is not null
        && new[] { ChordNetworkFileName, ChordCrfFileName }.All(name => File.Exists(Path.Combine(directory, name)));

    /// <summary>
    /// Reads TrayKey's chord model beside the key's files, each file once and checked against its pin. It is optional: without it the app shows no
    /// chords for a song, an expected state reported in <paramref name="reason"/>, not an error. One file without the other is as good as none. It
    /// is also false, with the reason, when ONNX Runtime itself cannot load, since the model could not run.
    /// </summary>
    public static bool TryReadChordModel([NotNullWhen(true)] out ChordModelData? model, out string reason) =>
        TryReadChordModel(FindDirectory(), out model, out reason);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static bool TryReadChordModel(string? directory, [NotNullWhen(true)] out ChordModelData? model, out string reason)
    {
        model = TryReadChordFiles(directory, [ChordNetworkFileName], ChordCrfFileName, out byte[][] graphs, out ChordCrf? crf, out reason)
            ? new ChordModelData(graphs[0], crf)
            : null;
        return model is not null;
    }

    /// <summary>Reads madmom's chord model, the same way: for comparing it with TrayKey's own.</summary>
    public static bool TryReadMadmomChordModel([NotNullWhen(true)] out MadmomChordModelData? model, out string reason) =>
        TryReadMadmomChordModel(FindDirectory(), out model, out reason);

    /// <summary>The same, from a given models directory (<c>null</c>: none was found).</summary>
    public static bool TryReadMadmomChordModel(string? directory, [NotNullWhen(true)] out MadmomChordModelData? model, out string reason)
    {
        model = TryReadChordFiles(
            directory, [MadmomChordFrontEndFileName, MadmomChordNetworkFileName], MadmomChordCrfFileName, out byte[][] graphs, out ChordCrf? crf,
            out reason)
            ? new MadmomChordModelData(graphs[0], graphs[1], crf)
            : null;
        return model is not null;
    }

    /// <summary>The graphs and the CRF of a chord model, all of them or none.</summary>
    private static bool TryReadChordFiles(
        string? directory, string[] graphNames, string crfName, out byte[][] graphs, [NotNullWhen(true)] out ChordCrf? crf, out string reason)
    {
        graphs = [];
        crf = null;
        if (directory is null)
        {
            reason = "No models directory was found. Run models/fetch-models.ps1.";
            return false;
        }

        string[] names = [.. graphNames, crfName];
        if (names.FirstOrDefault(name => !File.Exists(Path.Combine(directory, name))) is { } missing)
        {
            reason = $"No {missing} in '{directory}'. Run models/fetch-models.ps1.";
            return false;
        }

        var contents = new List<byte[]>();
        foreach (string name in names)
        {
            if (!KnownModels.TryRead(Path.Combine(directory, name), out byte[]? content, out reason))
            {
                return false;
            }

            contents.Add(content);
        }

        if (!OnnxRuntimeSetup.TryLoadRuntime(out reason))
        {
            return false;
        }

        try
        {
            crf = ChordCrf.Parse(KnownModels.Text(contents[^1]));
            graphs = [.. contents[..^1]];
            return true;
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException)
        {
            reason = $"{crfName} in '{directory}' is not readable: {exception.Message}";
            return false;
        }
    }

    private static bool TryReadBeatModelFile(string? directory, out string path, out byte[]? content, out string reason)
    {
        path = string.Empty;
        content = null;
        if (directory is null)
        {
            reason = "No models directory was found. Run models/fetch-models.ps1.";
            return false;
        }

        path = Path.Combine(directory, BeatModelFileName);
        if (!File.Exists(path))
        {
            reason = $"No {BeatModelFileName} in '{directory}'. Run models/fetch-models.ps1.";
            return false;
        }

        return KnownModels.TryRead(path, out content, out reason);
    }
}
