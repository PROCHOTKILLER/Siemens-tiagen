using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>Tag table export for WinCC Comfort / Advanced devices.</summary>
    internal static class ComfortHmiTagExporter
    {
        public static void ExportHmiTags(
            DiscoveredDevice disc,
            object hmi,
            string hmiRootAbs,
            string hmiRootRel,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            object tagFolder = hmi.GetType().GetProperty("TagFolder")?.GetValue(hmi, null);
            if (tagFolder == null) return;

            var summaries = new List<AiHmiTagTableSummary>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // [ERROR HANDLING AND EDGE CASES] Include DefaultTagTable explicitly if present on TagSystemFolder
            object defTable = tagFolder.GetType().GetProperty("DefaultTagTable")?.GetValue(tagFolder, null);
            if (defTable != null)
            {
                ExportSingleHmiTagTable(disc, defTable, string.Empty, hmiRootAbs, hmiRootRel, needRaw, needAi, visited, summaries, devEntry, index, result);
            }

            ExportHmiTagFolderRecursive(disc, tagFolder, string.Empty, hmiRootAbs, hmiRootRel, needRaw, needAi, visited, summaries, devEntry, index, result);

            if (needAi)
            {
                string path = Path.Combine(hmiRootAbs, "hmi-tags.json");
                WriteJson(path, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["tagTables"] = summaries
                });
                devEntry.Files.Add($"{hmiRootRel}/hmi-tags.json");
                result.Artifacts.Add(path);
            }
        }

        private static void ExportHmiTagFolderRecursive(
            DiscoveredDevice disc,
            object folder,
            string folderPath,
            string hmiRootAbs,
            string hmiRootRel,
            bool needRaw,
            bool needAi,
            HashSet<string> visited,
            List<AiHmiTagTableSummary> summaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            var tables = folder.GetType().GetProperty("TagTables")?.GetValue(folder, null) as IEnumerable;
            if (tables != null)
            {
                foreach (object table in tables)
                {
                    ExportSingleHmiTagTable(disc, table, folderPath, hmiRootAbs, hmiRootRel, needRaw, needAi, visited, summaries, devEntry, index, result);
                }
            }

            var subs = folder.GetType().GetProperty("Folders")?.GetValue(folder, null) as IEnumerable;
            if (subs != null)
            {
                foreach (object sub in subs)
                {
                    string subName = GetPropString(sub, "Name") ?? "Folder";
                    string next = string.IsNullOrEmpty(folderPath) ? subName : $"{folderPath}/{subName}";
                    ExportHmiTagFolderRecursive(disc, sub, next, hmiRootAbs, hmiRootRel, needRaw, needAi, visited, summaries, devEntry, index, result);
                }
            }
        }

        private static void ExportSingleHmiTagTable(
            DiscoveredDevice disc,
            object table,
            string folderPath,
            string hmiRootAbs,
            string hmiRootRel,
            bool needRaw,
            bool needAi,
            HashSet<string> visited,
            List<AiHmiTagTableSummary> summaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            string name = GetPropString(table, "Name") ?? "TagTable";
            string key = string.IsNullOrEmpty(folderPath) ? name : $"{folderPath}/{name}";
            if (!visited.Add(key)) return;

            string relDir = string.IsNullOrEmpty(folderPath) ? "tag-tables" : $"tag-tables/{SanitizeRelPath(folderPath)}";
            string fileName = SanitizeSegment(name) + ".xml";
            string relXml = $"{hmiRootRel}/{relDir}/{fileName}";

            string xmlContent = TryExportObjectToXml(
                table,
                needRaw ? Path.Combine(hmiRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName) : null,
                disc.Info.Name,
                "hmi-tags",
                key,
                index,
                out string writtenAbs);

            if (xmlContent == null) return;
            index.Stats.ExportedHmiTagTables++;

            if (needRaw && writtenAbs != null)
            {
                devEntry.Files.Add(relXml);
                result.Artifacts.Add(writtenAbs);
            }

            if (needAi)
            {
                AiHmiTagTableSummary sum = HmiMlAiSummarizer.SummarizeTagTableXml(xmlContent, folderPath, needRaw ? relXml : null);
                index.Stats.ExportedHmiTags += sum.Tags.Count;
                summaries.Add(sum);
            }
        }
    }
}
