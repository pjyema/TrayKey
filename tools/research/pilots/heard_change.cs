// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

// Can a track change be heard inside the key window?
//
// Reads full songs, measures a novelty signal between the oldest and newest 5 s of a 15 s window (the tray's key
// window), and compares two populations:
//   within  windows inside one song (every false alarm a restart the adopt-if allows once an hour)
//   across  songs spliced at 60 s (60 s of one, then the next from its 60th second), at the window positions whose
//           oldest third is all the first song and newest third all the second
// Two signals:
//   chroma  cosine distance between the ChromaProfiler profiles of the two thirds
//   key     Jensen-Shannon divergence, in bits, between the fused key distributions on the two thirds
// The key signal runs the models twice per window, so it samples more sparsely.
//
// A .NET 10 file-based program (run from the repository root; the models from models/ or TRAYKEY_MODELS):
//   dotnet run tools/research/pilots/heard_change.cs -- <datasets>\fmakv2\manifest-test.txt 80 chroma
//   dotnet run tools/research/pilots/heard_change.cs -- <datasets>\fmakv2\manifest-test.txt 80 key
// The results are in docs/research/key.md, "Track changes": measured and dropped.

#:project ../../../src/TrayKey.Audio/TrayKey.Audio.csproj
#:project ../../../src/TrayKey.KeyDetection/TrayKey.KeyDetection.csproj
#:property TargetFramework=net10.0-windows10.0.19041.0
#:property TreatWarningsAsErrors=false
#:property GenerateDocumentationFile=false
#:property EnforceCodeStyleInBuild=false
#:property RestorePackagesWithLockFile=false

using TrayKey.Audio;
using TrayKey.KeyDetection;

const int Rate = 22050;
string manifest = args[0];
int songs = int.Parse(args[1]);
bool keySignal = args.Length > 2 && args[2] == "key";

List<string> paths = [.. File.ReadAllLines(manifest)
    .Where(l => l.Contains('|'))
    .Select(l => Path.Combine(Path.GetDirectoryName(manifest)!, l.Split('|')[0].Trim()))
    .Take(songs)];

// A file-based program runs from a temporary folder, where ModelLocator's walk upwards finds no models: point it at the
// repository's models/ (run from the repository root) unless TRAYKEY_MODELS already says where they are.
if (Environment.GetEnvironmentVariable(ModelLocator.DirectoryEnvironmentVariable) is null)
{
    Environment.SetEnvironmentVariable(ModelLocator.DirectoryEnvironmentVariable, Path.GetFullPath("models"));
}

var profiler = new ChromaProfiler(Rate);
using FusedKeyDetector? fused = keySignal
    ? FusedKeyDetector.Default(
        ModelLocator.TryCreateSKeyDetector(out string why) ?? throw new InvalidOperationException(why),
        ModelLocator.TryCreateMadmomDetector(out why) ?? throw new InvalidOperationException(why))
    : null;

double Distance(ReadOnlySpan<float> oldest, ReadOnlySpan<float> newest)
{
    if (fused is null)
    {
        if (!profiler.TryProfile(oldest, out var a) || !profiler.TryProfile(newest, out var b))
        {
            return double.NaN;
        }

        double dot = 0, aa = 0, bb = 0;
        for (int i = 0; i < 12; i++)
        {
            dot += a![i] * b![i];
            aa += a[i] * a[i];
            bb += b[i] * b[i];
        }

        return 1 - (dot / Math.Sqrt(aa * bb));
    }

    if (!fused.TryAnalyze(oldest, out var pa) || !fused.TryAnalyze(newest, out var pb))
    {
        return double.NaN;
    }

    double jsd = 0;
    for (int k = 0; k < 24; k++)
    {
        double p = pa![k] + 1e-9, q = pb![k] + 1e-9, m = (p + q) / 2;
        jsd += (0.5 * p * Math.Log(p / m)) + (0.5 * q * Math.Log(q / m));
    }

    return jsd / Math.Log(2);
}

int third = Rate * 5, window = Rate * 15;
int withinStep = keySignal ? Rate * 5 : Rate, acrossStep = keySignal ? Rate : Rate / 2;
var within = new List<double>();
var across = new List<double>();
List<float[]> audio = [.. paths
    .Select(p =>
    {
        try { return AudioFileMonoSource.ReadAll(p, Rate); }
        catch (Exception) { return null; }   // an undecodable file is skipped, as --eval does
    })
    .Where(a => a is not null && a.Length > Rate * 70)
    .Select(a => a!)];
Console.Error.WriteLine($"{audio.Count} songs read");

foreach (float[] a in audio)
{
    for (int end = window; end <= a.Length; end += withinStep)
    {
        double d = Distance(a.AsSpan(end - window, third), a.AsSpan(end - third, third));
        if (!double.IsNaN(d)) within.Add(d);
    }
}

for (int i = 0; i + 1 < audio.Count; i++)
{
    int cut = Rate * 60;
    float[] joined = [.. audio[i].AsSpan(0, cut), .. audio[i + 1].AsSpan(cut, Math.Min(Rate * 40, audio[i + 1].Length - cut))];
    for (int end = cut + third; end <= cut + window - third; end += acrossStep)
    {
        double d = Distance(joined.AsSpan(end - window, third), joined.AsSpan(end - third, third));
        if (!double.IsNaN(d)) across.Add(d);
    }
}

within.Sort();
across.Sort();
double P(List<double> v, double q) => v[(int)Math.Min(v.Count - 1, q * v.Count)];
Console.WriteLine($"within songs ({within.Count} windows, {withinStep / (double)Rate:0.#} s apart): median {P(within, .5):F3}  p90 {P(within, .9):F3}  p99 {P(within, .99):F3}  p99.9 {P(within, .999):F3}  max {within[^1]:F3}");
Console.WriteLine($"across cuts  ({across.Count} windows): p10 {P(across, .1):F3}  p25 {P(across, .25):F3}  median {P(across, .5):F3}  p75 {P(across, .75):F3}");
double[] thresholds = keySignal ? [0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9] : [0.15, 0.2, 0.25, 0.3, 0.35, 0.4, 0.45, 0.5];
foreach (double t in thresholds)
{
    Console.WriteLine($"  threshold {t:F2}: within above {within.Count(d => d >= t) / (double)within.Count:P2}   across above {across.Count(d => d >= t) / (double)across.Count:P1}");
}
