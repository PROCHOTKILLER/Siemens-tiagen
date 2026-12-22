using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TiaGen.Core.Diff
{
    /// <summary>
    /// Offline semantic + line-based diff engine for two directories created by 'tiagen export'.
    /// Normalizes volatile export metadata (timestamps, paths, tool version) to avoid false positives.
    /// </summary>
    public static class ExportDiffEngine
    {
        private const int MaxUnifiedDiffLinesPerFile = 60;
        private const int MaxLcsMatrixCells = 400000;

        private static readonly HashSet<string> VolatileJsonKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ExportedAtUtc", "OutputDirectory", "ProjectPath", "ToolVersion", "Created"
        };

        private static readonly Regex VolatileXmlCreatedRegex = new Regex(
            @"<Created>[^<]*</Created>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static ExportDiffReport CompareDirectories(string baseDir, string targetDir)
        {
            if (string.IsNullOrWhiteSpace(baseDir) || !Directory.Exists(baseDir))
                throw new DirectoryNotFoundException($"Base export directory not found: '{baseDir}'.");
            if (string.IsNullOrWhiteSpace(targetDir) || !Directory.Exists(targetDir))
                throw new DirectoryNotFoundException($"Target export directory not found: '{targetDir}'.");

            string absBase = Path.GetFullPath(baseDir);
            string absTarget = Path.GetFullPath(targetDir);

            var report = new ExportDiffReport
            {
                BaseDirectory = absBase,
                TargetDirectory = absTarget,
                BaseProject = TryReadProjectName(absBase),
                TargetProject = TryReadProjectName(absTarget)
            };

            var baseFiles = EnumerateRelativeFiles(absBase);
            var targetFiles = EnumerateRelativeFiles(absTarget);

            var allRelPaths = new SortedSet<string>(baseFiles.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string k in targetFiles.Keys) allRelPaths.Add(k);

            foreach (string rel in allRelPaths)
            {
                // Skip top-level index.json (metadata envelope; individual artifacts are compared directly)
                if (string.Equals(rel, "index.json", StringComparison.OrdinalIgnoreCase))
                    continue;

                bool inBase = baseFiles.TryGetValue(rel, out string baseFile);
                bool inTarget = targetFiles.TryGetValue(rel, out string targetFile);

                // Structured semantic diff for key JSON summaries
                if (string.Equals(rel, "hardware.json", StringComparison.OrdinalIgnoreCase))
                {
                    CompareHardwareJson(inBase ? baseFile : null, inTarget ? targetFile : null, report);
                    continue;
                }

                if (rel.EndsWith("/tags.json", StringComparison.OrdinalIgnoreCase) ||
                    rel.EndsWith("/plc-tags.json", StringComparison.OrdinalIgnoreCase))
                {
                    string dev = ExtractDeviceFromRelPath(rel);
                    ComparePlcTagsJson(dev, inBase ? baseFile : null, inTarget ? targetFile : null, report);
                    continue;
                }

                if (rel.EndsWith("/blocks-summary.json", StringComparison.OrdinalIgnoreCase))
                {
                    string dev = ExtractDeviceFromRelPath(rel);
                    CompareSummaryCollectionJson(dev, "PlcBlocks", "blocks", inBase ? baseFile : null, inTarget ? targetFile : null, report);
                    continue;
                }

                if (rel.EndsWith("/plc-types.json", StringComparison.OrdinalIgnoreCase) ||
                    rel.EndsWith("/types-summary.json", StringComparison.OrdinalIgnoreCase))
                {
                    string dev = ExtractDeviceFromRelPath(rel);
                    CompareSummaryCollectionJson(dev, "PlcTypes", "types", inBase ? baseFile : null, inTarget ? targetFile : null, report);
                    continue;
                }

                if (rel.EndsWith("/hmi-tags.json", StringComparison.OrdinalIgnoreCase))
                {
                    string dev = ExtractDeviceFromRelPath(rel);
                    CompareHmiTagsJson(dev, inBase ? baseFile : null, inTarget ? targetFile : null, report);
                    continue;
                }

                if (rel.EndsWith("/drive-params.json", StringComparison.OrdinalIgnoreCase))
                {
                    string dev = ExtractDeviceFromRelPath(rel);
                    CompareDriveParamsJson(dev, inBase ? baseFile : null, inTarget ? targetFile : null, report);
                    continue;
                }

                // General text/code/JSON/XML artifact comparison (blocks, UDTs, TOs, HMI screens/scripts/textlists, etc.)
                CompareArtifactFile(rel, inBase ? baseFile : null, inTarget ? targetFile : null, report);
            }

            report.HasDifferences = report.Overall.Total > 0;
            return report;
        }

        private static void CompareHardwareJson(string baseFile, string targetFile, ExportDiffReport report)
        {
            var baseDevs = ReadHardwareDevices(baseFile);
            var targetDevs = ReadHardwareDevices(targetFile);

            var names = new SortedSet<string>(baseDevs.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string n in targetDevs.Keys) names.Add(n);

            foreach (string name in names)
            {
                bool inA = baseDevs.TryGetValue(name, out JObject a);
                bool inB = targetDevs.TryGetValue(name, out JObject b);

                if (!inA && inB)
                {
                    report.DeviceChanges.Add(new DiffEntry
                    {
                        Category = "Hardware",
                        Device = name,
                        Item = name,
                        Kind = DiffChangeKind.Added,
                        After = SummarizeDevice(b)
                    });
                    RecordCount(report, "Hardware", DiffChangeKind.Added);
                }
                else if (inA && !inB)
                {
                    report.DeviceChanges.Add(new DiffEntry
                    {
                        Category = "Hardware",
                        Device = name,
                        Item = name,
                        Kind = DiffChangeKind.Removed,
                        Before = SummarizeDevice(a)
                    });
                    RecordCount(report, "Hardware", DiffChangeKind.Removed);
                }
                else if (inA && inB)
                {
                    string normA = NormalizeJToken(a).ToString(Formatting.None);
                    string normB = NormalizeJToken(b).ToString(Formatting.None);
                    if (!string.Equals(normA, normB, StringComparison.Ordinal))
                    {
                        var diffs = DescribeObjectFieldDiffs(a, b, new[] { "Group", "Role", "Ip", "SubnetMask", "Subnet", "IoSystem", "IoController", "ModulesCount" });
                        report.DeviceChanges.Add(new DiffEntry
                        {
                            Category = "Hardware",
                            Device = name,
                            Item = name,
                            Kind = DiffChangeKind.Modified,
                            Before = SummarizeDevice(a),
                            After = SummarizeDevice(b),
                            Details = diffs.Count > 0 ? string.Join("; ", diffs) : "Device hardware/IO details changed"
                        });
                        RecordCount(report, "Hardware", DiffChangeKind.Modified);
                    }
                }
            }
        }

        private static void ComparePlcTagsJson(string device, string baseFile, string targetFile, ExportDiffReport report)
        {
            CompareKeyedEntries(report, "PlcTags", device, ReadPlcTags(baseFile), ReadPlcTags(targetFile), report.TagChanges);
        }

        private static void CompareHmiTagsJson(string device, string baseFile, string targetFile, ExportDiffReport report)
        {
            CompareKeyedEntries(report, "HmiTags", device, ReadHmiTags(baseFile), ReadHmiTags(targetFile), report.TagChanges);
        }

        private static void CompareDriveParamsJson(string device, string baseFile, string targetFile, ExportDiffReport report)
        {
            CompareKeyedEntries(report, "DriveParams", device, ReadDriveParams(baseFile), ReadDriveParams(targetFile), report.DriveParamChanges);
        }


        private static void CompareSummaryCollectionJson(
            string device,
            string category,
            string subFolder,
            string baseFile,
            string targetFile,
            ExportDiffReport report)
        {
            var baseMap = ReadNamedSummaryItems(baseFile);
            var targetMap = ReadNamedSummaryItems(targetFile);

            var names = new SortedSet<string>(baseMap.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string n in targetMap.Keys) names.Add(n);

            foreach (string name in names)
            {
                bool inA = baseMap.TryGetValue(name, out JObject a);
                bool inB = targetMap.TryGetValue(name, out JObject b);
                string relDisplay = $"plc/{device}/{subFolder}/{name}";

                if (!inA && inB)
                {
                    string[] linesB = NormalizeJToken(b).ToString(Formatting.Indented).Replace("\r\n", "\n").Split('\n');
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
                    string[] linesA = NormalizeJToken(a).ToString(Formatting.Indented).Replace("\r\n", "\n").Split('\n');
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
                    string[] linesA = NormalizeJToken(a).ToString(Formatting.Indented).Replace("\r\n", "\n").Split('\n');
                    string[] linesB = NormalizeJToken(b).ToString(Formatting.Indented).Replace("\r\n", "\n").Split('\n');
                    if (linesA.Length == linesB.Length && linesA.SequenceEqual(linesB, StringComparer.Ordinal))
                        continue;

                    var diffLines = ComputeCompactUnifiedDiff(linesA, linesB, out int added, out int removed, out bool truncated);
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

        private static Dictionary<string, JObject> ReadNamedSummaryItems(string file)
        {
            var map = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            if (file == null || !File.Exists(file)) return map;
            try
            {
                JToken root = JToken.Parse(File.ReadAllText(file, Encoding.UTF8));
                JArray items = root as JArray
                    ?? root["blocks"] as JArray
                    ?? root["Blocks"] as JArray
                    ?? root["types"] as JArray
                    ?? root["Types"] as JArray;

                if (items == null) return map;

                foreach (var obj in items.OfType<JObject>())
                {
                    string name = obj.Value<string>("Name") ?? obj.Value<string>("name");
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    string group = obj.Value<string>("Group") ?? obj.Value<string>("group") ?? obj.Value<string>("FolderPath") ?? "";
                    string key = string.IsNullOrWhiteSpace(group) ? name : $"{group}/{name}";
                    map[key] = obj;
                }
            }
            catch { }
            return map;
        }

        private static void CompareKeyedEntries(
            ExportDiffReport report,
            string category,
            string device,
            Dictionary<string, string> baseMap,
            Dictionary<string, string> targetMap,
            List<DiffEntry> sink)
        {
            var keys = new SortedSet<string>(baseMap.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (string k in targetMap.Keys) keys.Add(k);

            foreach (string key in keys)
            {
                bool inA = baseMap.TryGetValue(key, out string valA);
                bool inB = targetMap.TryGetValue(key, out string valB);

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
            string category = ClassifyCategory(relPath);
            string device = ExtractDeviceFromRelPath(relPath);
            string item = Path.GetFileNameWithoutExtension(relPath);

            if (baseFile == null && targetFile != null)
            {
                string[] newLines = ReadNormalizedLines(targetFile);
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
                string[] oldLines = ReadNormalizedLines(baseFile);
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

            string[] linesA = ReadNormalizedLines(baseFile);
            string[] linesB = ReadNormalizedLines(targetFile);

            if (linesA.Length == linesB.Length && linesA.SequenceEqual(linesB, StringComparer.Ordinal))
                return;

            var diffLines = ComputeCompactUnifiedDiff(linesA, linesB, out int added, out int removed, out bool truncated);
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

        private static string[] ReadNormalizedLines(string filePath)
        {
            string content = File.ReadAllText(filePath, Encoding.UTF8);
            string ext = Path.GetExtension(filePath);

            if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    JToken tok = JToken.Parse(content);
                    content = NormalizeJToken(tok).ToString(Formatting.Indented);
                }
                catch { }
            }
            else if (string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase))
            {
                content = VolatileXmlCreatedRegex.Replace(content, "<Created />");
            }

            content = content.Replace("\r\n", "\n").Replace("\r", "\n");
            return content.Split('\n');
        }

        private static JToken NormalizeJToken(JToken token)
        {
            if (token is JObject obj)
            {
                var copy = new JObject();
                foreach (var prop in obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (VolatileJsonKeys.Contains(prop.Name))
                        continue;
                    copy[prop.Name] = NormalizeJToken(prop.Value);
                }
                return copy;
            }

            if (token is JArray arr)
            {
                var copy = new JArray();
                foreach (var item in arr)
                    copy.Add(NormalizeJToken(item));
                return copy;
            }

            return token.DeepClone();
        }

        private static List<string> ComputeCompactUnifiedDiff(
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

        // -------------------------------------------------------------------
        // Rendering Helpers (Markdown & Console)
        // -------------------------------------------------------------------
        public static string RenderMarkdown(ExportDiffReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# TiaGen Export Diff Report");
            sb.AppendLine();
            sb.AppendLine($"- **Base:** `{report.BaseDirectory}` ({report.BaseProject ?? "unknown"})");
            sb.AppendLine($"- **Target:** `{report.TargetDirectory}` ({report.TargetProject ?? "unknown"})");
            sb.AppendLine($"- **Result:** {(report.HasDifferences ? $"Differences found (+{report.Overall.Added} / -{report.Overall.Removed} / ~{report.Overall.Modified})" : "No differences detected")}");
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

        public static string RenderConsole(ExportDiffReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"  Base  : {report.BaseProject ?? "(unknown)"} ({report.BaseDirectory})");
            sb.AppendLine($"  Target: {report.TargetProject ?? "(unknown)"} ({report.TargetDirectory})");

            if (!report.HasDifferences)
            {
                sb.AppendLine("  Result: No differences detected.");
                return sb.ToString();
            }

            sb.AppendLine($"  Changes: +{report.Overall.Added} added, -{report.Overall.Removed} removed, ~{report.Overall.Modified} modified");
            foreach (var kv in report.ByCategory.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                sb.AppendLine($"    - {kv.Key}: +{kv.Value.Added} / -{kv.Value.Removed} / ~{kv.Value.Modified}");

            foreach (var d in report.DeviceChanges.Take(15))
                sb.AppendLine($"    [{d.Kind}] Device {d.Device}: {FormatBeforeAfter(d)}");
            foreach (var t in report.TagChanges.Take(20))
                sb.AppendLine($"    [{t.Kind}] {t.Category} {t.Device}/{t.Item}: {FormatBeforeAfter(t)}");
            foreach (var p in report.DriveParamChanges.Take(20))
                sb.AppendLine($"    [{p.Kind}] Drive {p.Device}/{p.Item}: {FormatBeforeAfter(p)}");
            foreach (var f in report.FileChanges.Take(25))
                sb.AppendLine($"    [{f.Kind}] {f.RelativePath} (+{f.LinesAdded}/-{f.LinesRemoved})");

            return sb.ToString();
        }

        // -------------------------------------------------------------------
        // Readers & Classification Helpers
        // -------------------------------------------------------------------
        private static Dictionary<string, string> EnumerateRelativeFiles(string rootDir)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(rootDir, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(rootDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace('\\', '/');
                map[rel] = file;
            }
            return map;
        }

        private static string TryReadProjectName(string exportDir)
        {
            string idxPath = Path.Combine(exportDir, "index.json");
            if (!File.Exists(idxPath)) return null;
            try
            {
                var obj = JObject.Parse(File.ReadAllText(idxPath, Encoding.UTF8));
                return obj.Value<string>("ProjectName");
            }
            catch { return null; }
        }

        private static Dictionary<string, JObject> ReadHardwareDevices(string file)
        {
            var result = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            if (file == null || !File.Exists(file)) return result;
            try
            {
                var root = JObject.Parse(File.ReadAllText(file, Encoding.UTF8));
                if (root["Devices"] is JArray arr)
                {
                    foreach (var item in arr.OfType<JObject>())
                    {
                        string name = item.Value<string>("Name");
                        if (!string.IsNullOrWhiteSpace(name))
                            result[name] = item;
                    }
                }
            }
            catch { }
            return result;
        }

        private static Dictionary<string, string> ReadPlcTags(string file)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (file == null || !File.Exists(file)) return map;
            try
            {
                var root = JToken.Parse(File.ReadAllText(file, Encoding.UTF8));
                JArray tables = root["tagTables"] as JArray ?? root["TagTables"] as JArray ?? root as JArray;
                if (tables == null) return map;

                foreach (var tbl in tables.OfType<JObject>())
                {
                    string tblName = tbl.Value<string>("Name") ?? tbl.Value<string>("name") ?? "Default";
                    JArray tags = tbl["Tags"] as JArray ?? tbl["tags"] as JArray;
                    if (tags != null)
                    {
                        foreach (var tag in tags.OfType<JObject>())
                        {
                            string name = tag.Value<string>("Name") ?? tag.Value<string>("name");
                            if (string.IsNullOrWhiteSpace(name)) continue;
                            string dt = tag.Value<string>("DataType") ?? tag.Value<string>("dataType") ?? "";
                            string addr = tag.Value<string>("Address") ?? tag.Value<string>("LogicalAddress") ?? tag.Value<string>("address") ?? "";
                            map[$"{tblName}/{name}"] = $"{dt} @ {addr}".Trim();
                        }
                    }

                    JArray consts = tbl["Constants"] as JArray ?? tbl["constants"] as JArray;
                    if (consts != null)
                    {
                        foreach (var c in consts.OfType<JObject>())
                        {
                            string name = c.Value<string>("Name") ?? c.Value<string>("name");
                            if (string.IsNullOrWhiteSpace(name)) continue;
                            string dt = c.Value<string>("DataType") ?? c.Value<string>("dataType") ?? "";
                            string val = c.Value<string>("Value") ?? c.Value<string>("value") ?? "";
                            map[$"{tblName}/const:{name}"] = $"{dt} = {val}".Trim();
                        }
                    }
                }
            }
            catch { }
            return map;
        }

        private static Dictionary<string, string> ReadHmiTags(string file)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (file == null || !File.Exists(file)) return map;
            try
            {
                var root = JObject.Parse(File.ReadAllText(file, Encoding.UTF8));
                JArray tables = root["tagTables"] as JArray ?? root["TagTables"] as JArray;
                if (tables == null) return map;

                foreach (var tbl in tables.OfType<JObject>())
                {
                    string tblName = tbl.Value<string>("Name") ?? tbl.Value<string>("name") ?? "Default";
                    JArray tags = tbl["Tags"] as JArray ?? tbl["tags"] as JArray;
                    if (tags == null) continue;

                    foreach (var tag in tags.OfType<JObject>())
                    {
                        string name = tag.Value<string>("Name") ?? tag.Value<string>("name");
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        string dt = tag.Value<string>("DataType") ?? tag.Value<string>("dataType") ?? "";
                        string conn = tag.Value<string>("Connection") ?? tag.Value<string>("connection") ?? "internal";
                        string plcTag = tag.Value<string>("PlcTag") ?? tag.Value<string>("plcTag") ?? "";
                        map[$"{tblName}/{name}"] = string.IsNullOrEmpty(plcTag) ? $"{dt} ({conn})" : $"{dt} ({conn} -> {plcTag})";
                    }
                }
            }
            catch { }
            return map;
        }

        private static Dictionary<string, string> ReadDriveParams(string file)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (file == null || !File.Exists(file)) return map;
            try
            {
                var root = JObject.Parse(File.ReadAllText(file, Encoding.UTF8));
                JArray dos = root["driveObjects"] as JArray ?? root["DriveObjects"] as JArray;
                if (dos == null) return map;

                foreach (var dObj in dos.OfType<JObject>())
                {
                    string doName = dObj.Value<string>("Name") ?? dObj.Value<string>("name") ?? "DO";
                    JArray parms = dObj["Parameters"] as JArray ?? dObj["parameters"] as JArray;
                    if (parms == null) continue;

                    foreach (var p in parms.OfType<JObject>())
                    {
                        string pName = p.Value<string>("Name") ?? p.Value<string>("name") ?? p.Value<string>("Number");
                        if (string.IsNullOrWhiteSpace(pName)) continue;
                        string val = p["Value"]?.ToString() ?? p["value"]?.ToString() ?? "";
                        string unit = p.Value<string>("Unit") ?? p.Value<string>("unit") ?? "";
                        map[$"{doName}/{pName}"] = string.IsNullOrEmpty(unit) ? val : $"{val} {unit}";
                    }
                }
            }
            catch { }
            return map;
        }

        private static string SummarizeDevice(JObject d)
        {
            string role = d.Value<string>("Role") ?? "Other";
            string ip = d.Value<string>("Ip") ?? "";
            string grp = d.Value<string>("Group") ?? "";
            return $"[{role}]" + (string.IsNullOrEmpty(grp) ? "" : $" Group={grp}") + (string.IsNullOrEmpty(ip) ? "" : $" IP={ip}");
        }

        private static List<string> DescribeObjectFieldDiffs(JObject a, JObject b, string[] fields)
        {
            var list = new List<string>();
            foreach (string f in fields)
            {
                string va = a[f]?.ToString() ?? "";
                string vb = b[f]?.ToString() ?? "";
                if (!string.Equals(va, vb, StringComparison.Ordinal))
                    list.Add($"{f}: '{va}' -> '{vb}'");
            }
            return list;
        }

        private static string ClassifyCategory(string relPath)
        {
            string p = relPath.ToLowerInvariant();
            if (p.Contains("/blocks/") || p.EndsWith("/blocks-summary.json")) return "PlcBlocks";
            if (p.Contains("/types/") || p.EndsWith("/plc-types.json") || p.EndsWith("/types-summary.json")) return "PlcTypes";
            if (p.Contains("/technology-objects/") || p.EndsWith("/technology-objects.json")) return "TechnologyObjects";
            if (p.Contains("/tag-tables/")) return p.StartsWith("hmi/") ? "HmiTagTables" : "PlcTagTables";
            if (p.StartsWith("hmi/"))
            {
                if (p.Contains("screen")) return "HmiScreens";
                if (p.Contains("script")) return "HmiScripts";
                if (p.Contains("text-list") || p.Contains("textlist")) return "HmiTextLists";
                if (p.Contains("connection")) return "HmiConnections";
                if (p.Contains("alarm")) return "HmiAlarms";
                return "HmiOther";
            }
            if (p.StartsWith("vfd/")) return "Drives";
            if (p.EndsWith(".aml")) return "CaxAml";
            return "Other";
        }

        private static string ExtractDeviceFromRelPath(string relPath)
        {
            string[] parts = relPath.Split('/');
            return parts.Length >= 2 ? parts[1] : string.Empty;
        }

        private static string FormatBeforeAfter(DiffEntry e)
        {
            if (e.Kind == DiffChangeKind.Added) return e.After ?? "(added)";
            if (e.Kind == DiffChangeKind.Removed) return e.Before ?? "(removed)";
            if (!string.IsNullOrWhiteSpace(e.Details)) return e.Details;
            return $"'{e.Before}' -> '{e.After}'";
        }

        private static void RecordCount(ExportDiffReport report, string category, DiffChangeKind kind)
        {
            if (!report.ByCategory.TryGetValue(category, out DiffSummaryCounts cat))
            {
                cat = new DiffSummaryCounts();
                report.ByCategory[category] = cat;
            }

            switch (kind)
            {
                case DiffChangeKind.Added:
                    report.Overall.Added++;
                    cat.Added++;
                    break;
                case DiffChangeKind.Removed:
                    report.Overall.Removed++;
                    cat.Removed++;
                    break;
                case DiffChangeKind.Modified:
                    report.Overall.Modified++;
                    cat.Modified++;
                    break;
            }
        }
    }
}
