using System;
using System.Collections.Generic;

namespace TiaGen.Core.Json
{
    /// <summary>
    /// Finds the closest known name for a mistyped option or JSON field.
    /// </summary>
    public static class TextSuggestion
    {
        public static string FindClosest(string input, IEnumerable<string> candidates)
        {
            if (string.IsNullOrWhiteSpace(input) || candidates == null) return null;

            string wanted = input.ToLowerInvariant();
            string best = null;
            int bestDistance = int.MaxValue;
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                int distance = Distance(wanted, candidate.ToLowerInvariant());
                if (distance >= bestDistance) continue;
                best = candidate;
                bestDistance = distance;
            }

            // [ALGORITHM AND MATH] A third of the length keeps short names from matching something unrelated.
            int limit = Math.Max(1, wanted.Length / 3);
            return bestDistance <= limit ? best : null;
        }

        private static int Distance(string a, string b)
        {
            var previous = new int[b.Length + 1];
            var current = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) previous[j] = j;

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                }
                int[] swap = previous;
                previous = current;
                current = swap;
            }
            return previous[b.Length];
        }
    }
}
