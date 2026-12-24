using System;
using System.Collections.Generic;

namespace TiaGen.Core.Diff
{
    /// <summary>Compact unified diff of two line arrays.</summary>
    internal static class LineDiff
    {
        private const int MaxUnifiedDiffLinesPerFile = 60;
        private const int MaxLcsMatrixCells = 400000;

        internal static List<string> ComputeCompactUnifiedDiff(
            string[] a,
            string[] b,
            out int addedCount,
            out int removedCount,
            out bool truncated)
        {
            addedCount = 0;
            removedCount = 0;
            truncated = false;

            int prefix = 0;
            int minLen = Math.Min(a.Length, b.Length);
            while (prefix < minLen && string.Equals(a[prefix], b[prefix], StringComparison.Ordinal))
                prefix++;

            int suffix = 0;
            while (suffix < (minLen - prefix) &&
                   string.Equals(a[a.Length - 1 - suffix], b[b.Length - 1 - suffix], StringComparison.Ordinal))
                suffix++;

            int aMidLen = a.Length - prefix - suffix;
            int bMidLen = b.Length - prefix - suffix;

            var ops = new List<(char op, string line)>();

            if ((long)aMidLen * bMidLen <= MaxLcsMatrixCells && aMidLen > 0 && bMidLen > 0)
            {
                int[,] dp = new int[aMidLen + 1, bMidLen + 1];
                for (int i = aMidLen - 1; i >= 0; i--)
                {
                    for (int j = bMidLen - 1; j >= 0; j--)
                    {
                        if (string.Equals(a[prefix + i], b[prefix + j], StringComparison.Ordinal))
                            dp[i, j] = dp[i + 1, j + 1] + 1;
                        else
                            dp[i, j] = Math.Max(dp[i + 1, j], dp[i, j + 1]);
                    }
                }

                int x = 0, y = 0;
                while (x < aMidLen && y < bMidLen)
                {
                    if (string.Equals(a[prefix + x], b[prefix + y], StringComparison.Ordinal))
                    {
                        ops.Add((' ', a[prefix + x]));
                        x++;
                        y++;
                    }
                    else if (dp[x + 1, y] >= dp[x, y + 1])
                    {
                        ops.Add(('-', a[prefix + x]));
                        removedCount++;
                        x++;
                    }
                    else
                    {
                        ops.Add(('+', b[prefix + y]));
                        addedCount++;
                        y++;
                    }
                }
                while (x < aMidLen) { ops.Add(('-', a[prefix + x++])); removedCount++; }
                while (y < bMidLen) { ops.Add(('+', b[prefix + y++])); addedCount++; }
            }
            else
            {
                for (int i = 0; i < aMidLen; i++) { ops.Add(('-', a[prefix + i])); removedCount++; }
                for (int j = 0; j < bMidLen; j++) { ops.Add(('+', b[prefix + j])); addedCount++; }
            }

            var output = new List<string>();
            if (prefix > 0)
                output.Add("  " + a[prefix - 1]);

            for (int i = 0; i < ops.Count; i++)
            {
                bool isChange = ops[i].op != ' ';
                bool nearChange = isChange ||
                                  (i > 0 && ops[i - 1].op != ' ') ||
                                  (i + 1 < ops.Count && ops[i + 1].op != ' ');
                if (!nearChange) continue;

                if (output.Count >= MaxUnifiedDiffLinesPerFile)
                {
                    truncated = true;
                    break;
                }

                output.Add(ops[i].op + " " + ops[i].line);
            }

            if (!truncated && suffix > 0 && output.Count < MaxUnifiedDiffLinesPerFile)
                output.Add("  " + a[a.Length - suffix]);

            return output;
        }
    }
}
