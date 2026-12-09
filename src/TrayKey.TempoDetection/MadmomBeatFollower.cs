// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-FileCopyrightText: 2012-2014 Department of Computational Perception, Johannes Kepler University, Linz, Austria
// SPDX-FileCopyrightText: 2012-2014 Austrian Research Institute for Artificial Intelligence (OFAI), Vienna, Austria
// SPDX-License-Identifier: GPL-3.0-or-later AND BSD-2-Clause
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.TempoDetection;

/// <summary>The beat follower the app runs when madmom's beat model is there: the audio goes through <see cref="BeatFrontEnd"/>, madmom's eight
/// online LSTM networks (<see cref="BeatNetworks"/>) and its online DBN tracker (<see cref="BeatDbn"/>), 100 frames a second; each beat
/// the tracker declares goes to a <see cref="BeatTracker"/>, which says where the next ones fall. The onsets for the peaks come from
/// <see cref="LiveOnsets"/>, the tempo's own flux, as in <see cref="OnsetFollower"/>. It was chosen over a PLP on the app's flux, which is
/// on the beat a quarter of the time (docs/research/tempo-and-beat.md, "The beat light": 67 % CMLt on GTZAN, 84 % on Ballroom).</summary>
/// <remarks>Not thread-safe: one owner feeds it the samples as they come, in order.</remarks>
public sealed class MadmomBeatFollower : IBeatFollower
{
    private const double SamplesPerFrameAt22050 = 220.5;

    private readonly BeatModel model;
    private readonly BeatFrontEnd frontEnd;
    private readonly BeatNetworks networks;
    private readonly BeatDbn dbn;
    private readonly BeatTracker tracker;
    private readonly LiveOnsets onsets;
    private readonly Action<OnsetFrame> onOnsetFrame;
    private readonly Action<long, ReadOnlySpan<float>> onFeatures;
    private Action<long, double>? onset;
    private long fed;

    public MadmomBeatFollower(BeatModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model.SampleRate != 22050)
        {
            throw new ArgumentException($"The follower reads audio at 22,050 Hz, the model's is {model.SampleRate} Hz.", nameof(model));
        }

        this.model = model;
        frontEnd = new BeatFrontEnd(model.Bands);
        networks = new BeatNetworks(model.Networks);
        if (networks.Inputs != frontEnd.Inputs)
        {
            throw new ArgumentException("The networks do not read what the front end makes.", nameof(model));
        }

        dbn = new BeatDbn(model.MinBpm, model.MaxBpm);
        tracker = new BeatTracker(model.SampleRate);
        onsets = new LiveOnsets(model.SampleRate);

        // Made once: Add runs on every frame while the light is on, and a closure made there is a garbage object up to 120 times a second.
        onOnsetFrame = frame => onset!(frame.Index, frame.Onset);
        onFeatures = (index, features) =>
        {
            if (dbn.Step(networks.Step(features)))
            {
                tracker.Add(index * SamplesPerFrameAt22050);
            }
        };
    }

    public int SampleRate => model.SampleRate;

    public int OnsetHop => OnsetBands.HopSize;

    public int OnsetWindow => OnsetBands.FftSize;

    public BeatPrediction Prediction => tracker.PredictionAt(fed - 1);

    public void Add(ReadOnlySpan<float> samples, Action<long, double> onset)
    {
        ArgumentNullException.ThrowIfNull(onset);
        this.onset = onset;
        onsets.Add(samples, onOnsetFrame);
        frontEnd.Add(samples, onFeatures);
        fed += samples.Length;
    }

    public void SetRange(double? lowBpm, double? highBpm)
    {
        double low = Math.Max(model.MinBpm, lowBpm ?? model.MinBpm);
        double high = Math.Min(model.MaxBpm, highBpm ?? model.MaxBpm);
        if (high <= low)
        {
            // Nothing of it inside what the tracker follows: all of it.
            low = model.MinBpm;
            high = model.MaxBpm;
        }

        dbn.SetRange(low, high);
    }

    public void Reset()
    {
        frontEnd.Reset();
        networks.Reset();
        dbn.Reset();
        tracker.Reset();
        onsets.Reset();
        fed = 0;
    }
}
