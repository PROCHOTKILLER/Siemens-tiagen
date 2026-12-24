using System.Collections.Generic;
using System.Text;

namespace TiaGen.Core.Lad
{
    /// <summary>Quote- and bracket-aware splitting of symbolic operand paths.</summary>
    internal static class LadSymbolParser
    {
        public static string UnquoteIdentifier(string s)
        {
            if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
                return s.Substring(1, s.Length - 2);
            return s;
        }

        public static int FindTopLevelChar(string s, char target)
        {
            bool inQuotes = false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '"') inQuotes = !inQuotes;
                else if (!inQuotes && s[i] == target) return i;
            }
            return -1;
        }

        public static List<string> SplitTopLevelCommas(string s)
        {
            var parts = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;
            int depth = 0;

            foreach (char c in s)
            {
                if (c == '"') { inQuotes = !inQuotes; current.Append(c); continue; }
                if (!inQuotes)
                {
                    if (c == '[') depth++;
                    else if (c == ']' && depth > 0) depth--;
                    else if (c == ',' && depth == 0)
                    {
                        if (current.Length > 0) { parts.Add(current.ToString()); current.Clear(); }
                        continue;
                    }
                }
                current.Append(c);
            }

            if (current.Length > 0) parts.Add(current.ToString());
            return parts;
        }

        public static List<string> SplitSymbolSegments(string symbolPath)
        {
            var parts = new List<string>();
            var current = new StringBuilder();
            bool inQuotes = false;
            int bracketDepth = 0;

            foreach (char c in symbolPath)
            {
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                    current.Append(c);
                    continue;
                }
                if (!inQuotes)
                {
                    if (c == '[') bracketDepth++;
                    else if (c == ']' && bracketDepth > 0) bracketDepth--;
                    else if (c == '.' && bracketDepth == 0)
                    {
                        if (current.Length > 0)
                        {
                            parts.Add(current.ToString());
                            current.Clear();
                        }
                        continue;
                    }
                }
                current.Append(c);
            }

            if (current.Length > 0)
                parts.Add(current.ToString());

            return parts;
        }
    }
}
