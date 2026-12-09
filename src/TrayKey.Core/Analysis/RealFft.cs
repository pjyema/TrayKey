// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Analysis;

/// <summary>A radix-2 Fourier transform of a real signal, giving its power spectrum, for <see cref="RoomFloor"/>. Core depends on nothing, so
/// the FFT the detectors use (NAudio's) is not available here; this one is small, allocates nothing per call and is checked against the
/// definition. One per user: it owns its working arrays.</summary>
internal sealed class RealFft
{
    private readonly int size;
    private readonly double[] cosines;
    private readonly double[] sines;
    private readonly int[] reversed;
    private readonly double[] real;
    private readonly double[] imaginary;

    /// <param name="size">The length of the signal: a power of two, at least 4.</param>
    public RealFft(int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 4);
        if ((size & (size - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, null);
        }

        this.size = size;
        cosines = new double[size / 2];
        sines = new double[size / 2];
        for (int k = 0; k < size / 2; k++)
        {
            double angle = -2 * Math.PI * k / size;
            cosines[k] = Math.Cos(angle);
            sines[k] = Math.Sin(angle);
        }

        reversed = new int[size];
        int bits = (int)Math.Log2(size);
        for (int i = 0; i < size; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++)
            {
                r |= ((i >> b) & 1) << (bits - 1 - b);
            }

            reversed[i] = r;
        }

        real = new double[size];
        imaginary = new double[size];
    }

    public int Size => size;

    /// <summary>The power (squared magnitude) of bins 0 to <c>Size / 2</c> of <paramref name="signal"/>, with no scaling: a unit sine at a bin's
    /// centre gives <c>(Size / 2)²</c> there.</summary>
    public void Power(ReadOnlySpan<float> signal, Span<double> power)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(signal.Length, size);
        ArgumentOutOfRangeException.ThrowIfLessThan(power.Length, (size / 2) + 1);
        for (int i = 0; i < size; i++)
        {
            real[reversed[i]] = signal[i];
            imaginary[reversed[i]] = 0;
        }

        for (int length = 2; length <= size; length <<= 1)
        {
            int half = length / 2;
            int step = size / length;
            for (int start = 0; start < size; start += length)
            {
                for (int k = 0; k < half; k++)
                {
                    int even = start + k;
                    int odd = even + half;
                    double cosine = cosines[k * step];
                    double sine = sines[k * step];
                    double oddReal = (real[odd] * cosine) - (imaginary[odd] * sine);
                    double oddImaginary = (real[odd] * sine) + (imaginary[odd] * cosine);
                    real[odd] = real[even] - oddReal;
                    imaginary[odd] = imaginary[even] - oddImaginary;
                    real[even] += oddReal;
                    imaginary[even] += oddImaginary;
                }
            }
        }

        for (int bin = 0; bin <= size / 2; bin++)
        {
            power[bin] = (real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin]);
        }
    }
}
