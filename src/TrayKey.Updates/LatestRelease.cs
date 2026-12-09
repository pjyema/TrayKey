// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Text.Json;
using TrayKey.Core.Updates;

namespace TrayKey.Updates;

/// <summary>Reads GitHub's "latest release" JSON. It takes only the fields it needs, builds every address itself from the release's tag (an address
/// in the response is never used as it stands), and says "no" to anything that is not shaped as expected.</summary>
internal static class LatestRelease
{
    private const int LongestNotes = 8000;

    private const int DeepestJson = 16;

    /// <summary>The release's tag, version and the rest, or <c>false</c> when the JSON is not a release or its tag is not a version. A draft or a
    /// prerelease is also refused: the endpoint never returns one, so one that arrives is a reply that cannot be trusted.</summary>
    public static bool TryParse(ReadOnlySpan<byte> json, out ParsedRelease release)
    {
        release = null!;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { MaxDepth = DeepestJson });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Text(root, "tag_name") is not { } tag
                || Flag(root, "draft")
                || Flag(root, "prerelease"))
            {
                return false;
            }

            string number = tag.Length > 1 && tag[0] is 'v' or 'V' ? tag[1..] : tag;
            if (!SemanticVersion.TryParse(number, out SemanticVersion? version) || ReleaseLinks.PageFor(tag) is not { } page)
            {
                return false;
            }

            string notes = Text(root, "body") ?? string.Empty;
            if (notes.Length > LongestNotes)
            {
                notes = notes[..LongestNotes];
            }

            ReleaseAsset? installer = null;
            ReleaseAsset? checksums = null;
            if (root.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assets.EnumerateArray())
                {
                    installer ??= Asset(asset, tag, $"TrayKey-{version}-setup.exe");
                    checksums ??= Asset(asset, tag, "SHA256SUMS.txt");
                }
            }

            release = new ParsedRelease(version, new ReleaseInfo(version.ToString(), page, notes, installer, checksums));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The asset called <paramref name="wanted"/>, with its address built from the tag and its size, or <c>null</c> when this is another
    /// file or its entry is not as expected.</summary>
    private static ReleaseAsset? Asset(JsonElement asset, string tag, string wanted)
    {
        if (asset.ValueKind != JsonValueKind.Object || Text(asset, "name") != wanted)
        {
            return null;
        }

        long size = asset.TryGetProperty("size", out JsonElement number) && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt64(out long bytes) && bytes >= 0 ? bytes : -1;
        return size >= 0 && ReleaseLinks.DownloadFor(tag, wanted) is { } address ? new ReleaseAsset(wanted, address, size) : null;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
}
