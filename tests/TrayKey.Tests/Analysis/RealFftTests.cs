// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>The transform the room's floor reads spectra with: the definition, to rounding, for a real signal of a power of two.</summary>
public class RealFftTests
{
    private static double[] Naive(float[] signal)
    {
        int n = signal.Length;
        var power = new double[(n / 2) + 1];
        for (int k = 0; k <= n / 2; k++)
        {
            double real = 0;
            double imaginary = 0;
            for (int t = 0; t < n; t++)
            {
                double angle = -2 * Math.PI * k * t / n;
                real += signal[t] * Math.Cos(angle);
                imaginary += signal[t] * Math.Sin(angle);
            }

            power[k] = (real * real) + (imaginary * imaginary);
        }

        return power;
    }

    [Theory]
    [InlineData(4)]
    [InlineData(64)]
    [InlineData(256)]
    public void ItGivesTheDefinitionsPower_ToRounding(int size)
    {
        var random = new Random(size);
        float[] signal = [.. Enumerable.Range(0, size).Select(_ => (float)((random.NextDouble() * 2) - 1))];
        var fft = new RealFft(size);
        var power = new double[(size / 2) + 1];

        fft.Power(signal, power);

        double[] expected = Naive(signal);
        for (int k = 0; k < power.Length; k++)
        {
            Assert.Equal(expected[k], power[k], 8);
        }
    }

    [Fact]
    public void ASineAtABinsCentre_PutsAllOfItsPowerThere()
    {
        const int Size = 128;
        float[] signal = [.. Enumerable.Range(0, Size).Select(i => (float)Math.Sin(2 * Math.PI * 10 * i / Size))];
        var fft = new RealFft(Size);
        var power = new double[(Size / 2) + 1];

        fft.Power(signal, power);

        Assert.Equal(Math.Pow(Size / 2, 2), power[10], 2);
        Assert.All(power.Where((_, k) => k != 10), value => Assert.True(value < 1e-3));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(100)]
    [InlineData(2)]
    public void ASizeThatIsNotAPowerOfTwoOfAtLeastFour_IsRefused(int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RealFft(size));
    }

    [Fact]
    public void ASignalOfTheWrongLength_IsRefused()
    {
        var fft = new RealFft(64);

        Assert.Throws<ArgumentOutOfRangeException>(() => fft.Power(new float[32], new double[33]));
    }
}
