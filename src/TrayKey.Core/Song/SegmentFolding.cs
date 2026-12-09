// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Core.Song;

/// <summary>What the key sections and the chord segments have in common: pieces end to end that are too short to stand alone are given to their
/// longer neighbour, and neighbours that came to be the same are one piece.</summary>
internal static class SegmentFolding
{
    /// <summary>A stretch of one value, in whatever unit the caller counts (seconds, or frames).</summary>
    internal sealed record Piece<T>(double Start, double End, T Value)
    {
        public double Length => End - Start;
    }

    /// <summary>Gives the shortest piece to its longer neighbour (the earlier one on a tie; the only one at an end) and joins the equal
    /// neighbours that leaves, until every piece is at least <paramref name="shortest"/> long or only one is left.</summary>
    public static void FoldShortest<T>(List<Piece<T>> pieces, double shortest)
    {
        JoinEqual(pieces);
        while (pieces.Count > 1)
        {
            int index = 0;
            for (int i = 1; i < pieces.Count; i++)
            {
                if (pieces[i].Length < pieces[index].Length)
                {
                    index = i;
                }
            }

            if (pieces[index].Length >= shortest)
            {
                return;
            }

            Absorb(pieces, index, LongerNeighbour(pieces, index));
            JoinEqual(pieces);
        }
    }

    /// <summary>Gives the piece at <paramref name="index"/> to the neighbour at <paramref name="neighbour"/>, which keeps its own value.</summary>
    public static void Absorb<T>(List<Piece<T>> pieces, int index, int neighbour)
    {
        Piece<T> kept = pieces[neighbour];
        pieces[neighbour] = kept with { Start = Math.Min(kept.Start, pieces[index].Start), End = Math.Max(kept.End, pieces[index].End) };
        pieces.RemoveAt(index);
    }

    /// <summary>The longer of the pieces either side of <paramref name="index"/>, the earlier when they are as long, the only one at an
    /// end.</summary>
    public static int LongerNeighbour<T>(List<Piece<T>> pieces, int index)
    {
        if (index == 0)
        {
            return 1;
        }

        if (index == pieces.Count - 1)
        {
            return index - 1;
        }

        return pieces[index + 1].Length > pieces[index - 1].Length ? index + 1 : index - 1;
    }

    /// <summary>Makes one piece of every run of neighbours with the same value.</summary>
    public static void JoinEqual<T>(List<Piece<T>> pieces)
    {
        for (int i = pieces.Count - 1; i > 0; i--)
        {
            if (EqualityComparer<T>.Default.Equals(pieces[i].Value, pieces[i - 1].Value))
            {
                pieces[i - 1] = pieces[i - 1] with { End = pieces[i].End };
                pieces.RemoveAt(i);
            }
        }
    }
}
