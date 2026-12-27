using System;
using System.Linq;
using System.Text;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Diff
{
    /// <summary>Markdown and console rendering of an <see cref="ExportDiffReport"/>.</summary>
    internal static class DiffReportRenderer
    {
        internal static string RenderMarkdown(ExportDiffReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# TiaGen Export Diff Report");
            sb.AppendLine();

            bool incomplete = report.Problems.Count > 0;
            if (incomplete)
            {
                sb.AppendLine("## Could not compare");
                sb.AppendLine();
                foreach (string problem in report.Problems)
                    sb.AppendLine($"- {problem}");
                sb.AppendLine();
            }

            string outcome;
            if (report.HasDifferences)
            {
                outcome = $"Differences found (+{report.Overall.Added} / -{report.Overall.Removed} / ~{report.Overall.Modified})";
                if (incomplete) outcome += " (comparison incomplete)";
            }
            else
            {
                outcome = incomplete
                    ? "No differences found in the files that could be read (comparison incomplete)"
                    : "No differences detected";
            }

            sb.AppendLine($"- **Base:** `{report.BaseDirectory}` ({report.BaseProject ?? "unknown"})");
            sb.AppendLine($"- **Target:** `{report.TargetDirectory}` ({report.TargetProject ?? "unknown"})");
            sb.AppendLine($"- **Result:** {outcome}");
            sb.AppendLine();

            if (!report.HasDifferences)
                return sb.ToString();

            sb.AppendLine("## Summary by Category");
            sb.AppendLine();
            sb.AppendLine("| Category | Added | Removed | Modified |");
            sb.AppendLine("| :--- | ---: | ---: | ---: |");
            foreach (var kv in report.ByCategory.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                sb.AppendLine($"| {kv.Key} | {kv.Value.Added} | {kv.Value.Removed} | {kv.Value.Modified} |");
            }
            sb.AppendLine();

            if (report.DeviceChanges.Count > 0)
            {
                sb.AppendLine("## Hardware / Devices");
                sb.AppendLine();
                foreach (var d in report.DeviceChanges)
                    sb.AppendLine($"- **[{d.Kind}]** `{d.Device}`: {FormatBeforeAfter(d)}");
                sb.AppendLine();
            }

            if (report.TagChanges.Count > 0)
            {
                sb.AppendLine("## PLC & HMI Tags");
                sb.AppendLine();
                foreach (var t in report.TagChanges)
                    sb.AppendLine($"- **[{t.Kind}]** `{t.Device}` / `{t.Item}` ({t.Category}): {FormatBeforeAfter(t)}");
                sb.AppendLine();
            }

            if (report.DriveParamChanges.Count > 0)
            {
                sb.AppendLine("## SINAMICS Drive Parameters");
                sb.AppendLine();
                foreach (var p in report.DriveParamChanges)
                    sb.AppendLine($"- **[{p.Kind}]** `{p.Device}` / `{p.Item}`: {FormatBeforeAfter(p)}");
                sb.AppendLine();
            }

            if (report.FileChanges.Count > 0)
            {
                sb.AppendLine("## Blocks, Types & Artifacts");
                sb.AppendLine();
                foreach (var f in report.FileChanges)
                {
                    sb.AppendLine($"### [{f.Kind}] `{f.RelativePath}` (+{f.LinesAdded} / -{f.LinesRemoved})");
                    if (f.UnifiedDiff.Count > 0)
                    {
                        sb.AppendLine("```diff");
                        foreach (string line in f.UnifiedDiff)
                            sb.AppendLine(line);
                        if (f.DiffTruncated)
                            sb.AppendLine("... (diff truncated)");
                        sb.AppendLine("```");
                    }
                    sb.AppendLine();
                }
            }

            return sb.ToString();
        }

        internal static string RenderConsole(ExportDiffReport report)
        {
            var sb = new StringBuilder();
            bool incomplete = report.Problems.Count > 0;
            if (incomplete)
            {
                sb.AppendLine("  " + CoreText.Diff_ConsoleCouldNotCompare);
                foreach (string problem in report.Problems)
                    sb.AppendLine($"    - {problem}");
            }

            sb.AppendLine("  " + TextFormat.Format(CoreText.Diff_ConsoleBase, report.BaseProject ?? CoreText.Diff_ConsoleUnknown, report.BaseDirectory));
            sb.AppendLine("  " + TextFormat.Format(CoreText.Diff_ConsoleTarget, report.TargetProject ?? CoreText.Diff_ConsoleUnknown, report.TargetDirectory));

            if (!report.HasDifferences)
            {
                sb.AppendLine("  " + (incomplete
                    ? CoreText.Diff_ConsoleNoDifferencesInReadable
                    : CoreText.Diff_ConsoleNoDifferences));
                return sb.ToString();
            }

            sb.AppendLine("  " + TextFormat.Format(CoreText.Diff_ConsoleChanges, report.Overall.Added, report.Overall.Removed, report.Overall.Modified));
            foreach (var kv in report.ByCategory.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                sb.AppendLine($"    - {kv.Key}: +{kv.Value.Added} / -{kv.Value.Removed} / ~{kv.Value.Modified}");

            foreach (var d in report.DeviceChanges.Take(15))
                sb.AppendLine("    " + TextFormat.Format(CoreText.Diff_ConsoleDeviceChange, d.Kind, d.Device, FormatBeforeAfter(d)));
            foreach (var t in report.TagChanges.Take(20))
                sb.AppendLine($"    [{t.Kind}] {t.Category} {t.Device}/{t.Item}: {FormatBeforeAfter(t)}");
            foreach (var p in report.DriveParamChanges.Take(20))
                sb.AppendLine("    " + TextFormat.Format(CoreText.Diff_ConsoleDriveChange, p.Kind, p.Device, p.Item, FormatBeforeAfter(p)));
            foreach (var f in report.FileChanges.Take(25))
                sb.AppendLine($"    [{f.Kind}] {f.RelativePath} (+{f.LinesAdded}/-{f.LinesRemoved})");

            return sb.ToString();
        }

        private static string FormatBeforeAfter(DiffEntry e)
        {
            if (e.Kind == DiffChangeKind.Added) return e.After ?? "(added)";
            if (e.Kind == DiffChangeKind.Removed) return e.Before ?? "(removed)";
            if (!string.IsNullOrWhiteSpace(e.Details)) return e.Details;
            return $"'{e.Before}' -> '{e.After}'";
        }
    }
}
