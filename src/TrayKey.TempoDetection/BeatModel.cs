// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace TrayKey.TempoDetection;

/// <summary>What <c>madmom-beats.json</c> holds (<c>tools/models/export-madmom-beats.py</c>): the audio rate, the front end's filterbank, madmom's
/// eight online beat networks (whose activations are averaged) and the tempo range its tracker follows.</summary>
public sealed record BeatModel(
    int SampleRate, IReadOnlyList<BeatBand> Bands, IReadOnlyList<LstmNetworkWeights> Networks, double MinBpm, double MaxBpm)
{
    internal static BeatModel Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>For the tests: the app reads the model's checked bytes through <see cref="TryParse"/> and never a path of its own.
    /// Reads the file, or says why it cannot be read, with the one list of what a bad file
    /// throws, so that a damaged model means the light follows the energy and the peaks and not a crash.</summary>
    internal static bool TryLoad(string path, [NotNullWhen(true)] out BeatModel? model, out string reason)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (IOException exception)
        {
            model = null;
            reason = $"{exception.GetType().Name}: {exception.Message}";
            return false;
        }

        return TryParse(json, out model, out reason);
    }

    /// <summary>The same for the text of the file, for a caller that has it checked already and will not open the file a second time.</summary>
    public static bool TryParse(string json, [NotNullWhen(true)] out BeatModel? model, out string reason)
    {
        try
        {
            model = Parse(json);
            reason = string.Empty;
            return true;
        }
        catch (Exception exception) when (
            exception is InvalidDataException or FormatException or KeyNotFoundException or JsonException
                or InvalidOperationException or ArgumentNullException)
        {
            model = null;
            reason = $"{exception.GetType().Name}: {exception.Message}";
            return false;
        }
    }

    public static BeatModel Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.GetProperty("format").GetInt32() != 1)
        {
            throw new InvalidDataException("madmom-beats.json is of a format this version does not read.");
        }

        JsonElement dbn = root.GetProperty("dbn");
        return new BeatModel(
            root.GetProperty("sampleRate").GetInt32(),
            [.. root.GetProperty("bands").EnumerateArray().Select(band => new BeatBand(
                band.GetProperty("first").GetInt32(),
                [.. band.GetProperty("weights").EnumerateArray().Select(w => (float)w.GetDouble())]))],
            [.. root.GetProperty("networks").EnumerateArray().Select(ReadNetwork)],
            dbn.GetProperty("min_bpm").GetDouble(),
            dbn.GetProperty("max_bpm").GetDouble());
    }

    public static LstmNetworkWeights ReadNetwork(JsonElement network)
    {
        LstmLayerWeights[] layers =
        [
            .. network.GetProperty("layers").EnumerateArray().Select(layer => new LstmLayerWeights(
                layer.GetProperty("inputs").GetInt32(),
                layer.GetProperty("units").GetInt32(),
                Floats(layer.GetProperty("weights")),
                Floats(layer.GetProperty("bias")),
                Floats(layer.GetProperty("peephole")))),
        ];
        JsonElement output = network.GetProperty("output");
        return new LstmNetworkWeights(layers, Floats(output.GetProperty("weights")), (float)output.GetProperty("bias").GetDouble());
    }

    private static float[] Floats(JsonElement base64)
    {
        byte[] bytes = Convert.FromBase64String(base64.GetString()!);
        var values = new float[bytes.Length / sizeof(float)];
        for (int i = 0; i < values.Length; i++)
        {
            // The file is little endian whatever the host (the exporter writes '<f4').
            values[i] = BitConverter.Int32BitsToSingle(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(i * sizeof(float))));
        }

        return values;
    }
}
