using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>Exporter for WinCC Comfort / Advanced (HmiTarget) devices.</summary>
    internal static class ComfortHmiExporter
    {
        public static void Export(
            DiscoveredDevice disc,
            object hmi,
            ExportRequest request,
            string hmiRootAbs,
            string hmiRootRel,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            if (request.ExportHmiConnections)
            {
                ExportHmiConnections(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
            }

            if (request.ExportHmiTags)
            {
                ComfortHmiTagExporter.ExportHmiTags(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
            }

            if (request.ExportHmiScreens)
            {
                WarnAboutUnexportableObjects(result);
                ComfortHmiScreenExporter.ExportHmiScreens(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
            }

            if (request.ExportHmiScripts)
            {
                ExportHmiScripts(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
            }

            if (request.ExportHmiTextLists)
            {
                ExportHmiTextLists(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
            }
        }

        /// <summary>Added once per export, however many panels it covers.</summary>
        private static void WarnAboutUnexportableObjects(ToolResult result)
        {
            const string code = "HMI_OBJECTS_NOT_EXPORTABLE";
            if (result.Diagnostics.Any(d => d.Code == code)) return;

            result.Diagnostics.AddWarning(code,
                "Openness V17 does not export, among others, alarm views, trends, recipe views, tables, screen windows, " +
                "the HTML browser, alarm lists or the integrated HMI-PLC connection, so an exported screen may be incomplete.");
        }

        private static void ExportHmiConnections(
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
            var conns = hmi.GetType().GetProperty("Connections")?.GetValue(hmi, null) as IEnumerable;
            if (conns == null) return;

            var summaries = new List<AiHmiConnectionSummary>();
            foreach (object conn in conns)
            {
                string name = GetPropString(conn, "Name") ?? "Connection";
                string fileName = SanitizeSegment(name) + ".xml";
                string relXml = $"{hmiRootRel}/connections/{fileName}";

                string xmlContent = TryExportObjectToXml(
                    conn,
                    needRaw ? Path.Combine(hmiRootAbs, "connections", fileName) : null,
                    disc.Info.Name,
                    "hmi-connections",
                    name,
                    index,
                    out string writtenAbs);

                if (xmlContent == null) continue;
                index.Stats.ExportedHmiConnections++;

                if (needRaw && writtenAbs != null)
                {
                    devEntry.Files.Add(relXml);
                    result.Artifacts.Add(writtenAbs);
                }

                if (needAi)
                {
                    summaries.Add(HmiMlAiSummarizer.SummarizeConnectionXml(xmlContent, needRaw ? relXml : null));
                }
            }

            if (needAi)
            {
                string path = Path.Combine(hmiRootAbs, "hmi-connections.json");
                WriteJson(path, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["connections"] = summaries
                });
                devEntry.Files.Add($"{hmiRootRel}/hmi-connections.json");
                result.Artifacts.Add(path);
            }
        }

        private static void ExportHmiScripts(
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
            object scriptFolder = hmi.GetType().GetProperty("VBScriptFolder")?.GetValue(hmi, null);
            if (scriptFolder == null) return;

            var summaries = new List<AiHmiScriptSummary>();
            ExportHmiScriptFolderRecursive(disc, scriptFolder, string.Empty, hmiRootAbs, hmiRootRel, needRaw, needAi, summaries, devEntry, index, result);

            if (needAi && summaries.Count > 0)
            {
                string path = Path.Combine(hmiRootAbs, "hmi-scripts.json");
                WriteJson(path, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["scripts"] = summaries
                });
                devEntry.Files.Add($"{hmiRootRel}/hmi-scripts.json");
                result.Artifacts.Add(path);
            }
        }

        private static void ExportHmiScriptFolderRecursive(
            DiscoveredDevice disc,
            object folder,
            string folderPath,
            string hmiRootAbs,
            string hmiRootRel,
            bool needRaw,
            bool needAi,
            List<AiHmiScriptSummary> summaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            var scripts = folder.GetType().GetProperty("VBScripts")?.GetValue(folder, null) as IEnumerable;
            if (scripts != null)
            {
                foreach (object sc in scripts)
                {
                    string name = GetPropString(sc, "Name") ?? "Script";
                    string relDir = string.IsNullOrEmpty(folderPath) ? "scripts" : $"scripts/{SanitizeRelPath(folderPath)}";
                    string fileName = SanitizeSegment(name) + ".xml";
                    string relXml = $"{hmiRootRel}/{relDir}/{fileName}";

                    string xmlContent = TryExportObjectToXml(
                        sc,
                        needRaw ? Path.Combine(hmiRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName) : null,
                        disc.Info.Name,
                        "hmi-scripts",
                        string.IsNullOrEmpty(folderPath) ? name : $"{folderPath}/{name}",
                        index,
                        out string writtenAbs);

                    if (xmlContent == null) continue;
                    index.Stats.ExportedHmiScripts++;

                    if (needRaw && writtenAbs != null)
                    {
                        devEntry.Files.Add(relXml);
                        result.Artifacts.Add(writtenAbs);
                    }

                    if (needAi)
                    {
                        summaries.Add(HmiMlAiSummarizer.SummarizeVbScriptXml(xmlContent, folderPath, needRaw ? relXml : null));
                    }
                }
            }

            var subs = folder.GetType().GetProperty("Folders")?.GetValue(folder, null) as IEnumerable;
            if (subs != null)
            {
                foreach (object sub in subs)
                {
                    string subName = GetPropString(sub, "Name") ?? "Folder";
                    string next = string.IsNullOrEmpty(folderPath) ? subName : $"{folderPath}/{subName}";
                    ExportHmiScriptFolderRecursive(disc, sub, next, hmiRootAbs, hmiRootRel, needRaw, needAi, summaries, devEntry, index, result);
                }
            }
        }

        private static void ExportHmiTextLists(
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
            var textLists = hmi.GetType().GetProperty("TextLists")?.GetValue(hmi, null) as IEnumerable;
            if (textLists == null) return;

            var summaries = new List<AiHmiTextListSummary>();
            foreach (object tl in textLists)
            {
                string name = GetPropString(tl, "Name") ?? "TextList";
                string fileName = SanitizeSegment(name) + ".xml";
                string relXml = $"{hmiRootRel}/text-lists/{fileName}";

                string xmlContent = TryExportObjectToXml(
                    tl,
                    needRaw ? Path.Combine(hmiRootAbs, "text-lists", fileName) : null,
                    disc.Info.Name,
                    "hmi-textlists",
                    name,
                    index,
                    out string writtenAbs);

                if (xmlContent == null) continue;
                index.Stats.ExportedHmiTextLists++;

                if (needRaw && writtenAbs != null)
                {
                    devEntry.Files.Add(relXml);
                    result.Artifacts.Add(writtenAbs);
                }

                if (needAi)
                {
                    summaries.Add(HmiMlAiSummarizer.SummarizeTextListXml(xmlContent, needRaw ? relXml : null));
                }
            }

            if (needAi && summaries.Count > 0)
            {
                string path = Path.Combine(hmiRootAbs, "hmi-textlists.json");
                WriteJson(path, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["textLists"] = summaries
                });
                devEntry.Files.Add($"{hmiRootRel}/hmi-textlists.json");
                result.Artifacts.Add(path);
            }
        }
    }
}
