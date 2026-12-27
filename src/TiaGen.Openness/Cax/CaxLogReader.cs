using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Cax
{
    /// <summary>Copies the useful lines of a CAx log into the operation summary.</summary>
    internal static class CaxLogReader
    {
        // [INTENT AND RATIONALE] The end of the log holds the errors and the final counts.
        private const int KeptLines = 50;

        public static void ReadInto(CaxOperationSummary summary)
        {
            if (!File.Exists(summary.LogFile)) return;

            string[] lines;
            try
            {
                lines = File.ReadAllLines(summary.LogFile, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                summary.Warnings.Add(TextFormat.Format(OpennessText.Cax_LogNotReadable, summary.LogFile, ex.Message));
                return;
            }

            List<string> useful = lines
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && !Contains(line, ": DEBUG:"))
                .ToList();

            summary.Errors.AddRange(useful.Where(line => Contains(line, ": ERROR:")));
            summary.Warnings.AddRange(useful.Where(line => Contains(line, ": WARN") && !Contains(line, ": ERROR:")));
            summary.LogLines.AddRange(useful.Skip(Math.Max(0, useful.Count - KeptLines)));
        }

        private static bool Contains(string line, string marker) => line.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
