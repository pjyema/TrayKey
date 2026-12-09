// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Evaluation;

/// <summary>The exact two-sided sign test: were more tracks moved up than down by more than chance would move them?</summary>
/// <remarks>
/// It reads the tracks a change moved by a whole error class (right, a fifth, the relative, the parallel, other): <c>up</c>
/// better, <c>down</c> worse, the unchanged ones set aside. Under "the change does nothing" each moved track is equally
/// likely to go either way, so the count going down is binomial with p = 1/2.
/// </remarks>
public static class SignTest
{
    /// <summary>The probability of a split at least this lopsided, either way, if the change did nothing.</summary>
    public static double TwoSidedPValue(int up, int down)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(up);
        ArgumentOutOfRangeException.ThrowIfNegative(down);

        int n = up + down;
        if (n == 0)
        {
            return 1.0;
        }

        // P(X <= k) for X ~ Binomial(n, 1/2), summed in log space so a thousand moved tracks do not underflow.
        int k = Math.Min(up, down);
        double logTerm = n * Math.Log(0.5);
        double logTail = logTerm;
        for (int i = 0; i < k; i++)
        {
            logTerm += Math.Log(n - i) - Math.Log(i + 1);
            double larger = Math.Max(logTail, logTerm);
            logTail = larger + Math.Log(Math.Exp(logTail - larger) + Math.Exp(logTerm - larger));
        }

        return Math.Min(1.0, 2 * Math.Exp(logTail));
    }
}
