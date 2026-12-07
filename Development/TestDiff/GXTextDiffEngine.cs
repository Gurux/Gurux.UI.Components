// --------------------------------------------------------------------------
// Gurux Ltd
//
// Copyright (c) Gurux Ltd.
//
// This file is part of Gurux Device Framework.
//
// Commit: $Format:%H$
// Date:   $Format:%cI$
//
// This software is available under either of the following licenses:
//
// 1. GNU General Public License, version 2 only (GPL-2.0-only).
//    See the LICENSE file included with this distribution.
//
// 2. A commercial license granted by Gurux Ltd under a separate written
//    agreement. Use under this option requires a valid commercial license
//    and is governed by the terms of that agreement.
//
// If you have not obtained a commercial license from Gurux Ltd,
// use of this software is governed by GPL-2.0-only.
//
// Commercial licensing: https://www.gurux.fi/
//
// SPDX-License-Identifier: GPL-2.0-only OR LicenseRef-Gurux-Commercial
// --------------------------------------------------------------------------

using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Gurux.UI.Components.TestDiff;

/// <summary>Compares text tokens or parsed bytes without allocating a quadratic matrix.</summary>
internal static class GXTextDiffEngine
{
    // Bound UI-thread work for adversarial/repetitive inputs, not just memory use.
    private const long MaximumWork = 20_000_000;

    internal sealed record Result(string OriginalHtml, string ChangedHtml, bool Identical);

    internal static Result Compare(string? original, string? changed, bool hex)
    {
        string[] left = hex ? HexTokens(original, "Original") : Words(original);
        string[] right = hex ? HexTokens(changed, "Changed") : Words(changed);
        var (leftFlags, rightFlags) = Differences(left, right);
        return new Result(
            Render(original, left, leftFlags, "gx-diff-removed", hex),
            Render(changed, right, rightFlags, "gx-diff-added", hex),
            hex ? !leftFlags.Any(x => x) && !rightFlags.Any(x => x)
                : string.Equals(original ?? "", changed ?? "", StringComparison.Ordinal));
    }

    internal static string NormalizeHex(string? value) => string.Join(" ", HexTokens(value, "Input"));

    private static string[] HexTokens(string? value, string side)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        var bytes = new List<byte>();
        foreach (string part in Regex.Split(value.Trim(), @"[\s:\-]+"))
        {
            if (part.Length == 0) continue;
            string digits = part.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? part[2..] : part;
            if (digits.Length == 0 || digits.Length % 2 != 0 || digits.Any(c => !Uri.IsHexDigit(c)))
                throw new FormatException($"{side}: enter complete hexadecimal bytes (for example 01 AB FF).");
            bytes.AddRange(Convert.FromHexString(digits));
        }
        return bytes.Select(b => b.ToString("X2")).ToArray();
    }

    private static string[] Words(string? value) =>
        Regex.Matches(value ?? "", @"\S+").Select(m => m.Value).ToArray();

    private static (bool[] Left, bool[] Right) Differences(string[] left, string[] right)
    {
        var leftFlags = Enumerable.Repeat(true, left.Length).ToArray();
        var rightFlags = Enumerable.Repeat(true, right.Length).ToArray();
        var pending = new Stack<(int L, int LE, int R, int RE)>();
        pending.Push((0, left.Length, 0, right.Length));
        long work = 0;
        while (pending.TryPop(out var region))
        {
            var (l, le, r, re) = region;
            // Common edges are unambiguous and make large nearly equal buffers cheap.
            while (l < le && r < re && left[l] == right[r])
            {
                leftFlags[l++] = false;
                rightFlags[r++] = false;
            }
            while (l < le && r < re && left[le - 1] == right[re - 1])
            {
                leftFlags[--le] = false;
                rightFlags[--re] = false;
            }
            if (l == le || r == re) continue;
            // Longest contiguous common block, using two rows of working storage.
            work += (long)(le - l) * (re - r);
            if (work > MaximumWork)
                throw new InvalidOperationException("Comparison is too large. Compare smaller sections of the input.");
            var previous = new int[re - r + 1];
            var current = new int[previous.Length];
            int best = 0, bestL = l, bestR = r;
            for (int i = l; i < le; ++i)
            {
                Array.Clear(current);
                for (int j = r; j < re; ++j)
                {
                    if (left[i] != right[j]) continue;
                    int length = current[j - r + 1] = previous[j - r] + 1;
                    if (length > best)
                    {
                        best = length;
                        bestL = i - length + 1;
                        bestR = j - length + 1;
                    }
                }
                (previous, current) = (current, previous);
            }
            if (best == 0) continue;
            Array.Fill(leftFlags, false, bestL, best);
            Array.Fill(rightFlags, false, bestR, best);
            pending.Push((bestL + best, le, bestR + best, re));
            pending.Push((l, bestL, r, bestR));
        }
        return (leftFlags, rightFlags);
    }

    private static string Render(string? text, string[] tokens, bool[] flags, string differenceClass, bool hex)
    {
        var html = new StringBuilder();
        if (hex)
        {
            for (int i = 0; i < tokens.Length; i++)
            {
                if (i % 16 == 0)
                {
                    if (i != 0) html.Append('\n');
                    html.Append("<span class=\"gx-diff-offset\" aria-hidden=\"true\">")
                        .Append(i.ToString("X8")).Append("  </span>");
                }
                html.Append("<span class=\"").Append(flags[i] ? differenceClass : "gx-diff-equal")
                    .Append("\" data-offset=\"").Append(i.ToString("X8"))
                    .Append("\" title=\"Offset 0x").Append(i.ToString("X8"))
                    .Append("\">").Append(tokens[i]).Append("</span> ");
            }
        }
        else
        {
            int index = 0;
            foreach (Match token in Regex.Matches(text ?? "", @"\S+|\s+"))
            {
                bool different = !char.IsWhiteSpace(token.Value[0]) && flags[index++];
                if (different) html.Append("<span class=\"").Append(differenceClass).Append("\">");
                html.Append(WebUtility.HtmlEncode(token.Value));
                if (different) html.Append("</span>");
            }
        }
        return html.ToString();
    }
}
