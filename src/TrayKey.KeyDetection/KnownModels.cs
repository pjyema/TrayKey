// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace TrayKey.KeyDetection;

/// <summary>
/// The model files the app loads, each with the SHA-256 that <c>models/fetch-models.ps1</c> pins for it. A file is read only if it is the pinned
/// one: the models are fetched by hand into a folder the person can write to, and a file swapped there would otherwise decide what the app
/// shows, or what ONNX Runtime parses. A file that is not the pinned one is reported as an unexpected file, and the app goes on as it does when
/// the file is missing.
/// </summary>
public static class KnownModels
{
    /// <summary>
    /// File name to the lowercase hex SHA-256 of the file. A test reads the same pins out of the fetch script, so the two cannot drift.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Hashes { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["traykey-key.onnx"] = "05af047c9a2f2304a83dc960f9812f04a84551b4cf5e483a6bbb3f992a83c510",
        ["traykey-chords.onnx"] = "9e6fae0faae14bc1cef5bd67c829f41840f41843f009844a1fd51644445d4358",
        ["traykey-chords-crf.json"] = "e20ef070507f9fed88f78b62501c9d5838e71019dad8e622b9e518b4dc8fb16f",
        ["skey.onnx"] = "50bac66d5b02868afad07a0b159f08495cc3f5d8492654587e828ed4686412b1",
        ["skey-keys.json"] = "e13a27bae5731b7a5335e22b110ff75fa0dba8a04f436f16768169a212297e71",
        ["madmom-key.onnx"] = "ec341eeaa4b87e81393f3b9522ea4ef322643c780b1937fb721b4fe81cf8face",
        ["madmom-key-keys.json"] = "d0c57e81de7b2e61563caa4fac56579a534f662d114dadf0e458e7fe1e98eafb",
        ["madmom-beats.json"] = "cbd0482103fd37d7cf6ec846abba71361079321d551cfefc7805816300ca1acb",
        ["madmom-chords-frontend.onnx"] = "b491da4f6a9b3bc702a73a12cc9f55b5f64df0d96ddc3ba6790189119ff19948",
        ["madmom-chords.onnx"] = "4d63b8a339c7b5b23c3605b02f6cd3cd6df9caf56ed97ac0412098819918ab49",
        ["madmom-chords-crf.json"] = "d6d6364e52d260341c6e89408df5a776f11a28c27e93417c1b99926230aace37",
    };

    /// <summary>
    /// <c>null</c> when the file at <paramref name="path"/> is the one pinned for its name; otherwise why not, in words for the log and the
    /// diagnostics. A name the app does not pin, and a file that cannot be read, are unexpected too. Whoever goes on to load the file reads it
    /// with <see cref="TryRead"/> instead: this reads it once to say yes, and a second reading is a file that may have changed in between.
    /// </summary>
    public static string? Check(string path) => TryRead(path, out _, out string reason) ? null : reason;

    /// <summary>
    /// Reads the file at <paramref name="path"/> once and says whether it is the one pinned for its name. The bytes returned are the ones that
    /// were hashed, so what is loaded from them is exactly what was checked: a file swapped between a check and a second opening is never
    /// parsed. Otherwise <paramref name="reason"/> says why not (see <see cref="Check"/>).
    /// </summary>
    public static bool TryRead(string path, [NotNullWhen(true)] out byte[]? content, out string reason)
    {
        content = null;
        string name = Path.GetFileName(path);
        if (!Hashes.TryGetValue(name, out string? expected))
        {
            reason = $"{name} is not a model file this version loads (unexpected file).";
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            reason = $"{name} in '{Path.GetDirectoryName(path)}' could not be read ({exception.GetType().Name}; unexpected file).";
            return false;
        }

        if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), expected, StringComparison.Ordinal))
        {
            reason = $"{name} in '{Path.GetDirectoryName(path)}' is not the file this version expects (unexpected file). " +
                     "Run models/fetch-models.ps1 -Force.";
            return false;
        }

        content = bytes;
        reason = string.Empty;
        return true;
    }

    /// <summary>Text from a file's bytes as <see cref="File.ReadAllText(string)"/> gives it: UTF-8, without a byte order mark.</summary>
    internal static string Text(byte[] content) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(content).TrimStart('\uFEFF');
}
