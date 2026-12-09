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

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Gurux.UI.Components.TestDiff;

/// <summary>Compares text tokens or parsed bytes without allocating a quadratic matrix.</summary>
internal static partial class GXTextDiffEngine
{
    /// <summary>Limits token-pair comparisons to bound processing time for repetitive inputs.</summary>
    private const long MaximumWork = 20_000_000;

    /// <summary>Matches separators between hexadecimal byte groups.</summary>
    [GeneratedRegex(@"[\s:\-]+")]
    private static partial Regex HexSeparatorRegex();

    /// <summary>Matches words used to align text inputs.</summary>
    [GeneratedRegex(@"\S+")]
    private static partial Regex WordRegex();

    /// <summary>Matches words and whitespace for rendering text inputs.</summary>
    [GeneratedRegex(@"\S+|\s+")]
    private static partial Regex TextTokenRegex();

    /// <summary>Contains encoded comparison markup and the equality result for the selected mode.</summary>
    /// <param name="OriginalHtml">HTML showing removed tokens in the original input.</param>
    /// <param name="ChangedHtml">HTML showing added tokens in the changed input.</param>
    /// <param name="Identical">Whether the inputs are equal as text or parsed bytes.</param>
    internal sealed record Result(string OriginalHtml, string ChangedHtml, bool Identical);

    /// <summary>Highlights changed words or bytes while preserving whitespace in text mode.</summary>
    /// <param name="original">Original input; null is treated as empty.</param>
    /// <param name="changed">Changed input; null is treated as empty.</param>
    /// <param name="hex">Whether to parse hexadecimal bytes instead of comparing words.</param>
    /// <returns>Encoded markup for both inputs and their equality result.</returns>
    /// <exception cref="FormatException">Hexadecimal input contains incomplete or invalid bytes.</exception>
    /// <exception cref="InvalidOperationException">The comparison exceeds the processing limit.</exception>
    internal static Result Compare(string? original, string? changed, bool hex)
    {
        string[] left = hex ? HexTokens(original, Properties.Resources.TextDiffInvalidOriginalHex) : Words(original);
        string[] right = hex ? HexTokens(changed, Properties.Resources.TextDiffInvalidChangedHex) : Words(changed);
        var (leftFlags, rightFlags) = Differences(left, right);
        return new Result(
            Render(original, left, leftFlags, "gx-diff-removed", hex),
            Render(changed, right, rightFlags, "gx-diff-added", hex),
            hex ? !leftFlags.Any(x => x) && !rightFlags.Any(x => x)
                : string.Equals(original ?? "", changed ?? "", StringComparison.Ordinal));
    }

    /// <summary>Formats hexadecimal input as uppercase byte pairs separated by spaces.</summary>
    /// <param name="value">Hexadecimal input; null or whitespace is treated as empty.</param>
    /// <returns>Normalized byte pairs, or an empty string when no bytes are supplied.</returns>
    /// <exception cref="FormatException">The input contains incomplete or invalid bytes.</exception>
    internal static string NormalizeHex(string? value) => string.Join(" ", HexTokens(value, Properties.Resources.TextDiffInvalidInputHex));

    /// <summary>Parses compact or separated hexadecimal bytes with optional 0x prefixes.</summary>
    /// <param name="value">Bytes separated by whitespace, colons or hyphens, or compact bytes.</param>
    /// <param name="errorMessage">Complete localized message to report for malformed input.</param>
    /// <returns>One uppercase hexadecimal token per parsed byte.</returns>
    /// <exception cref="FormatException">A token is empty after its prefix or contains invalid byte pairs.</exception>
    private static string[] HexTokens(string? value, string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }
        var bytes = new List<byte>();
        foreach (string part in HexSeparatorRegex().Split(value.Trim()))
        {
            if (part.Length == 0)
            {
                continue;
            }
            string digits = part.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? part[2..] : part;
            if (digits.Length == 0 || digits.Length % 2 != 0 || digits.Any(c => !Uri.IsHexDigit(c)))
            {
                throw new FormatException(errorMessage);
            }
            bytes.AddRange(Convert.FromHexString(digits));
        }
        return [.. bytes.Select(b => b.ToString("X2"))];
    }

    /// <summary>Extracts non-whitespace tokens without changing their text or order.</summary>
    /// <param name="value">Text to tokenize; null is treated as empty.</param>
    /// <returns>The words used to align the two inputs.</returns>
    private static string[] Words(string? value) =>
        [.. WordRegex().Matches(value ?? "").Select(m => m.Value)];

    /// <summary>Marks unmatched tokens by recursively aligning the longest common contiguous blocks.</summary>
    /// <param name="left">Tokens from the original input.</param>
    /// <param name="right">Tokens from the changed input.</param>
    /// <returns>Flags indicating removed tokens on the left and added tokens on the right.</returns>
    /// <exception cref="InvalidOperationException">Token-pair comparisons exceed <see cref="MaximumWork"/>.</exception>
    /// <remarks>Uses two working rows instead of allocating a matrix for all token pairs.</remarks>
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
            if (l == le || r == re)
            {
                continue;
            }
            // Longest contiguous common block, using two rows of working storage.
            work += (long)(le - l) * (re - r);
            if (work > MaximumWork)
            {
                throw new InvalidOperationException(Properties.Resources.TextDiffComparisonTooLarge);
            }
            var previous = new int[re - r + 1];
            var current = new int[previous.Length];
            int best = 0, bestL = l, bestR = r;
            for (int i = l; i < le; ++i)
            {
                Array.Clear(current);
                for (int j = r; j < re; ++j)
                {
                    if (left[i] != right[j])
                    {
                        continue;
                    }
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
            if (best == 0)
            {
                continue;
            }
            Array.Fill(leftFlags, false, bestL, best);
            Array.Fill(rightFlags, false, bestR, best);
            pending.Push((bestL + best, le, bestR + best, re));
            pending.Push((l, bestL, r, bestR));
        }
        return (leftFlags, rightFlags);
    }

    /// <summary>Encodes text and wraps differences in spans, adding byte offsets in hex mode.</summary>
    /// <param name="text">Original text whose whitespace is preserved in text mode.</param>
    /// <param name="tokens">Words or normalized bytes represented by the difference flags.</param>
    /// <param name="flags">Flags identifying the tokens to highlight.</param>
    /// <param name="differenceClass">CSS class applied to highlighted tokens.</param>
    /// <param name="hex">Whether to render byte rows with hexadecimal offsets.</param>
    /// <returns>HTML safe for rendering as markup.</returns>
    private static string Render(string? text, string[] tokens, bool[] flags, string differenceClass, bool hex)
    {
        var html = new StringBuilder();
        if (hex)
        {
            for (int i = 0; i < tokens.Length; i++)
            {
                if (i % 16 == 0)
                {
                    if (i != 0)
                    {
                        html.Append('\n');
                    }
                    html.Append("<span class=\"gx-diff-offset\" aria-hidden=\"true\">")
                        .Append(i.ToString("X8")).Append("  </span>");
                }
                html.Append("<span class=\"").Append(flags[i] ? differenceClass : "gx-diff-equal")
                    .Append("\" data-offset=\"").Append(i.ToString("X8"))
                    .Append("\" title=\"").Append(WebUtility.HtmlEncode(string.Format(
                        CultureInfo.CurrentCulture, Properties.Resources.TextDiffByteOffset, i)))
                    .Append("\">").Append(tokens[i]).Append("</span> ");
            }
        }
        else
        {
            int index = 0;
            foreach (Match token in TextTokenRegex().Matches(text ?? ""))
            {
                bool different = !char.IsWhiteSpace(token.Value[0]) && flags[index++];
                if (different)
                {
                    html.Append("<span class=\"").Append(differenceClass).Append("\">");
                }
                html.Append(WebUtility.HtmlEncode(token.Value));
                if (different)
                {
                    html.Append("</span>");
                }
            }
        }
        return html.ToString();
    }
}
