using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;
using static TiaGen.Core.Diff.DiffRecorder;

namespace TiaGen.Core.Diff
{
    /// <summary>
    /// Offline semantic + line-based diff engine for two directories created by 'tiagen export'.
    /// Normalizes volatile export metadata (timestamps, paths, tool version) to avoid false positives.
    /// </summary>
    public static class ExportDiffEngine
    {
        public static ExportDiffReport CompareDirectories(string baseDir, string targetDir)
        {
            if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir))
                throw new DirectoryNotFoundException(TextFormat.Format(CoreText.Diff_BaseDirectoryNotFound, baseDir));
            if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir))
                throw new DirectoryNotFoundException(TextFormat.Format(CoreText.Diff_TargetDirectoryNotFound, targetDir));

            string absBase = Path.GetFullPath(baseDir);
            string absTarget = Path.GetFullPath(targetDir);

            var report = new ExportDiffReport
            {
                BaseDirectory = absBase,
                TargetDirectory = absTarget
            };

            var baseReader = new ExportFileReader(absBase, "base", report.Problems);
            var targetReader = new ExportFileReader(absTarget, "target", report.Problems);
            report.BaseProject = baseReader.TryReadProjectName();
            report.TargetProject = targetReader.TryReadProjectName();

            var allRelPaths = new SortedSet<string>(baseReader.Files.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string k in targetReader.Files.Keys) allRelPaths.Add(k);

            foreach (string rel in allRelPaths)
            {
                // [INTENT AND RATIONALE] Skip top-level index.json (metadata envelope; individual artifacts are compared directly)
                if (string.Equals(rel, "index.json", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Structured semantic diff for key JSON summaries
                if (string.Equals(rel, "hardware.json", StringComparison.OrdinalIgnoreCase))
                {
                    HardwareDiffComparer.Compare(rel, baseReader, targetReader, report);
                    continue;
                }

                if (rel.EndsWith("/tags.json", StringComparison.OrdinalIgnoreCase) ||
                    rel.EndsWith("/plc-tags.json", StringComparison.OrdinalIgnoreCase))
                {
                    var baseMap = baseReader.ReadPlcTags(rel, out bool baseUnreadable);
                    var targetMap = targetReader.ReadPlcTags(rel, out bool targetUnreadable);
                    CompareKeyedEntries(report, "PlcTags", ExtractDeviceFromRelPath(rel), baseMap, targetMap,
                        baseUnreadable || targetUnreadable, report.TagChanges);
                    continue;
                }

                if (rel.EndsWith("/blocks-summary.json", StringComparison.OrdinalIgnoreCase))
                {
                    CompareSummaryCollectionJson(rel, "PlcBlocks", "blocks", baseReader, targetReader, report);
                    continue;
                }

                if (rel.EndsWith("/plc-types.json", StringComparison.OrdinalIgnoreCase) ||
                    rel.EndsWith("/types-summary.json", StringComparison.OrdinalIgnoreCase))
                {
                    CompareSummaryCollectionJson(rel, "PlcTypes", "types", baseReader, targetReader, report);
                    continue;
                }

                if (rel.EndsWith("/hmi-tags.json", StringComparison.OrdinalIgnoreCase))
                {
                    var baseMap = baseReader.ReadHmiTags(rel, out bool baseUnreadable);
                    var targetMap = targetReader.ReadHmiTags(rel, out bool targetUnreadable);
                    CompareKeyedEntries(report, "HmiTags", ExtractDeviceFromRelPath(rel), baseMap, targetMap,
                        baseUnreadable || targetUnreadable, report.TagChanges);
                    continue;
                }

                if (rel.EndsWith("/drive-params.json", StringComparison.OrdinalIgnoreCase))
                {
                    var baseMap = baseReader.ReadDriveParams(rel, out bool baseUnreadable);
                    var targetMap = targetReader.ReadDriveParams(rel, out bool targetUnreadable);
                    CompareKeyedEntries(report, "DriveParams", ExtractDeviceFromRelPath(rel), baseMap, targetMap,
                        baseUnreadable || targetUnreadable, report.DriveParamChanges);
                    continue;
                }

                // General text/code/JSON/XML artifact comparison (blocks, UDTs, TOs, HMI screens/scripts/textlists, etc.)
                CompareArtifactFile(rel, baseReader.FindFile(rel), targetReader.FindFile(rel), report);
            }

            report.HasDifferences = report.Overall.Total > 0;
            return report;
        }

        public static string RenderMarkdown(ExportDiffReport report) => DiffReportRenderer.RenderMarkdown(report);

        public static string RenderConsole(ExportDiffReport report) => DiffReportRenderer.RenderConsole(report);

        private static void CompareSummaryCollectionJson(
            string rel,
            string category,
            string subFolder,
            ExportFileReader baseReader,
            ExportFileReader targetReader,
            ExportDiffReport report)
        {
            string device = ExtractDeviceFromRelPath(rel);
            var baseMap = baseReader.ReadNamedSummaryItems(rel, out bool baseUnreadable);
            var targetMap = targetReader.ReadNamedSummaryItems(rel, out bool targetUnreadable);
            bool incomplete = baseUnreadable || targetUnreadable;

            var names = new SortedSet<string>(baseMap.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string n in targetMap.Keys) names.Add(n);

            foreach (string name in names)
            {
                bool inA = baseMap.TryGetValue(name, out JObject a);
                bool inB = targetMap.TryGetValue(name, out JObject b);
                if (incomplete && !(inA && inB)) continue;
                string relDisplay = $"plc/{device}/{subFolder}/{name}";

                if (!inA && inB)
                {
                    string[] linesB = ToNormalizedLines(b);
                    report.FileChanges.Add(new DiffFileEntry
                    {
                        Category = category,
                        Device = device,
                        Item = name,
                        RelativePath = relDisplay,
                        Kind = DiffChangeKind.Added,
                        LinesAdded = linesB.Length
                    });
                    RecordCount(report, category, DiffChangeKind.Added);
                }
                else if (inA && !inB)
                {
                    string[] linesA = ToNormalizedLines(a);
                    report.FileChanges.Add(new DiffFileEntry
                    {
                        Category = category,
                        Device = device,
                        Item = name,
                        RelativePath = relDisplay,
                        Kind = DiffChangeKind.Removed,
                        LinesRemoved = linesA.Length
                    });
                    RecordCount(report, category, DiffChangeKind.Removed);
                }
                else if (inA && inB)
                {
                    string[] linesA = ToNormalizedLines(a);
                    string[] linesB = ToNormalizedLines(b);
                    if (linesA.Length == linesB.Length && linesA.SequenceEqual(linesB, StringComparer.Ordinal))
                        continue;

                    var diffLines = LineDiff.ComputeCompactUnifiedDiff(linesA, linesB, out int added, out int removed, out bool truncated);
                    if (added == 0 && removed == 0) continue;

                    report.FileChanges.Add(new DiffFileEntry
                    {
                        Category = category,
                        Device = device,
                        Item = name,
                        RelativePath = relDisplay,
                        Kind = DiffChangeKind.Modified,
                        LinesAdded = added,
                        LinesRemoved = removed,
                        UnifiedDiff = diffLines,
                        DiffTruncated = truncated
                    });
                    RecordCount(report, category, DiffChangeKind.Modified);
                }
            }
        }

        private static string[] ToNormalizedLines(JObject item)
        {
            return ExportFileReader.NormalizeJToken(item).ToString(Formatting.Indented).Replace("\r\n", "\n").Split('\n');
        }

        private static void CompareKeyedEntries(
            ExportDiffReport report,
            string category,
            string device,
            Dictionary<string, string> baseMap,
            Dictionary<string, string> targetMap,
            bool incomplete,
            List<DiffEntry> sink)
        {
            var keys = new SortedSet<string>(baseMap.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string k in targetMap.Keys) keys.Add(k);

            foreach (string key in keys)
            {
                bool inA = baseMap.TryGetValue(key, out string valA);
                bool inB = targetMap.TryGetValue(key, out string valB);
                if (incomplete && !(inA && inB)) continue;

                if (!inA && inB)
                {
                    sink.Add(new DiffEntry { Category = category, Device = device, Item = key, Kind = DiffChangeKind.Added, After = valB });
                    RecordCount(report, category, DiffChangeKind.Added);
                }
                else if (inA && !inB)
                {
                    sink.Add(new DiffEntry { Category = category, Device = device, Item = key, Kind = DiffChangeKind.Removed, Before = valA });
                    RecordCount(report, category, DiffChangeKind.Removed);
                }
                else if (inA && inB && !string.Equals(valA, valB, StringComparison.Ordinal))
                {
                    sink.Add(new DiffEntry { Category = category, Device = device, Item = key, Kind = DiffChangeKind.Modified, Before = valA, After = valB });
                    RecordCount(report, category, DiffChangeKind.Modified);
                }
            }
        }

        private static void CompareArtifactFile(string relPath, string baseFile, string targetFile, ExportDiffReport report)
        {
            try
            {
                CompareReadableArtifact(relPath, baseFile, targetFile, report);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                report.Problems.Add($"{relPath}: {ex.Message}");
            }
        }

        private static void CompareReadableArtifact(string relPath, string baseFile, string targetFile, ExportDiffReport report)
        {
            string category = ClassifyCategory(relPath);
            string device = ExtractDeviceFromRelPath(relPath);
            string item = Path.GetFileNameWithoutExtension(relPath);

            if (baseFile == null && targetFile != null)
            {
                string[] newLines = ExportFileReader.ReadNormalizedLines(targetFile);
                report.FileChanges.Add(new DiffFileEntry
                {
                    Category = category,
                    Device = device,
                    Item = item,
                    RelativePath = relPath,
                    Kind = DiffChangeKind.Added,
                    LinesAdded = newLines.Length
                });
                RecordCount(report, category, DiffChangeKind.Added);
                return;
            }

            if (baseFile != null && targetFile == null)
            {
                string[] oldLines = ExportFileReader.ReadNormalizedLines(baseFile);
                report.FileChanges.Add(new DiffFileEntry
                {
                    Category = category,
                    Device = device,
                    Item = item,
                    RelativePath = relPath,
                    Kind = DiffChangeKind.Removed,
                    LinesRemoved = oldLines.Length
                });
                RecordCount(report, category, DiffChangeKind.Removed);
                return;
            }

            string[] linesA = ExportFileReader.ReadNormalizedLines(baseFile);
            string[] linesB = ExportFileReader.ReadNormalizedLines(targetFile);

            if (linesA.Length == linesB.Length && linesA.SequenceEqual(linesB, StringComparer.Ordinal))
                return;

            var diffLines = LineDiff.ComputeCompactUnifiedDiff(linesA, linesB, out int added, out int removed, out bool truncated);
            if (added == 0 && removed == 0)
                return;

            report.FileChanges.Add(new DiffFileEntry
            {
                Category = category,
                Device = device,
                Item = item,
                RelativePath = relPath,
                Kind = DiffChangeKind.Modified,
                LinesAdded = added,
                LinesRemoved = removed,
                UnifiedDiff = diffLines,
                DiffTruncated = truncated
            });
            RecordCount(report, category, DiffChangeKind.Modified);
        }

        private static string ClassifyCategory(string relPath)
        {
            const StringComparison exact = StringComparison.Ordinal;
            string p = relPath.ToLowerInvariant();
            if (p.Contains("/blocks/") || p.EndsWith("/blocks-summary.json", exact)) return "PlcBlocks";
            if (p.Contains("/types/") || p.EndsWith("/plc-types.json", exact) || p.EndsWith("/types-summary.json", exact)) return "PlcTypes";
            if (p.Contains("/technology-objects/") || p.EndsWith("/technology-objects.json", exact)) return "TechnologyObjects";
            if (p.Contains("/tag-tables/")) return p.StartsWith("hmi/", exact) ? "HmiTagTables" : "PlcTagTables";
            if (p.StartsWith("hmi/", exact))
            {
                if (p.Contains("screen")) return "HmiScreens";
                if (p.Contains("script")) return "HmiScripts";
                if (p.Contains("text-list") || p.Contains("textlist")) return "HmiTextLists";
                if (p.Contains("connection")) return "HmiConnections";
                if (p.Contains("alarm")) return "HmiAlarms";
                return "HmiOther";
            }
            if (p.StartsWith("drives/", exact) || p.StartsWith("vfd/", exact)) return "Drives";
            if (p.EndsWith(".aml", exact)) return "CaxAml";
            return "Other";
        }

        private static string ExtractDeviceFromRelPath(string relPath)
        {
            string[] parts = relPath.Split('/');
            return parts.Length >= 2 ? parts[1] : string.Empty;
        }
    }
}
