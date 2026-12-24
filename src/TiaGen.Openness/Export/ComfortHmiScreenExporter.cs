using System.Collections;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>Screen, template, popup and slide-in export for WinCC Comfort / Advanced devices.</summary>
    internal static class ComfortHmiScreenExporter
    {
        public static void ExportHmiScreens(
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
            var summaries = new List<AiHmiScreenSummary>();

            // 1. Standard screens
            object screenFolder = hmi.GetType().GetProperty("ScreenFolder")?.GetValue(hmi, null);
            if (screenFolder != null)
                ExportHmiScreenFolderRecursive(disc, screenFolder, "Screen", "Screens", "screens", string.Empty, hmiRootAbs, hmiRootRel, needRaw, needAi, summaries, devEntry, index, result);

            // 2. Templates
            object tplFolder = hmi.GetType().GetProperty("ScreenTemplateFolder")?.GetValue(hmi, null);
            if (tplFolder != null)
                ExportHmiScreenFolderRecursive(disc, tplFolder, "Template", "ScreenTemplates", "screen-templates", string.Empty, hmiRootAbs, hmiRootRel, needRaw, needAi, summaries, devEntry, index, result);

            // 3. Popups
            object popFolder = hmi.GetType().GetProperty("ScreenPopupFolder")?.GetValue(hmi, null);
            if (popFolder != null)
                ExportHmiScreenFolderRecursive(disc, popFolder, "Popup", "ScreenPopups", "screen-popups", string.Empty, hmiRootAbs, hmiRootRel, needRaw, needAi, summaries, devEntry, index, result);

            // 4. Slide-ins
            object slideFolder = hmi.GetType().GetProperty("ScreenSlideinFolder")?.GetValue(hmi, null);
            if (slideFolder != null)
            {
                var slideins = slideFolder.GetType().GetProperty("ScreenSlideins")?.GetValue(slideFolder, null) as IEnumerable;
                if (slideins != null)
                {
                    foreach (object sl in slideins)
                    {
                        string slName = GetPropString(sl, "SlideinType") ?? "Slidein";
                        string relXml = $"{hmiRootRel}/screen-slideins/{SanitizeSegment(slName)}.xml";
                        string xmlContent = TryExportObjectToXml(
                            sl,
                            needRaw ? Path.Combine(hmiRootAbs, "screen-slideins", SanitizeSegment(slName) + ".xml") : null,
                            disc.Info.Name, "hmi-screens", slName, index, out string writtenAbs);
                        if (xmlContent == null) continue;
                        index.Stats.ExportedHmiScreens++;
                        if (needRaw && writtenAbs != null) { devEntry.Files.Add(relXml); result.Artifacts.Add(writtenAbs); }
                        if (needAi) summaries.Add(HmiMlAiSummarizer.SummarizeScreenXml(xmlContent, "Slidein", string.Empty, needRaw ? relXml : null));
                    }
                }
            }

            if (needAi)
            {
                string path = Path.Combine(hmiRootAbs, "hmi-screens.json");
                WriteJson(path, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["screens"] = summaries
                });
                devEntry.Files.Add($"{hmiRootRel}/hmi-screens.json");
                result.Artifacts.Add(path);
            }
        }

        private static void ExportHmiScreenFolderRecursive(
            DiscoveredDevice disc,
            object folder,
            string kind,
            string itemsProp,
            string baseDir,
            string folderPath,
            string hmiRootAbs,
            string hmiRootRel,
            bool needRaw,
            bool needAi,
            List<AiHmiScreenSummary> summaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            var items = folder.GetType().GetProperty(itemsProp)?.GetValue(folder, null) as IEnumerable;
            if (items != null)
            {
                foreach (object scr in items)
                {
                    string name = GetPropString(scr, "Name") ?? kind;
                    string relDir = string.IsNullOrEmpty(folderPath) ? baseDir : $"{baseDir}/{SanitizeRelPath(folderPath)}";
                    string fileName = SanitizeSegment(name) + ".xml";
                    string relXml = $"{hmiRootRel}/{relDir}/{fileName}";

                    string xmlContent = TryExportObjectToXml(
                        scr,
                        needRaw ? Path.Combine(hmiRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName) : null,
                        disc.Info.Name,
                        "hmi-screens",
                        string.IsNullOrEmpty(folderPath) ? name : $"{folderPath}/{name}",
                        index,
                        out string writtenAbs);

                    if (xmlContent == null) continue;
                    index.Stats.ExportedHmiScreens++;

                    if (needRaw && writtenAbs != null)
                    {
                        devEntry.Files.Add(relXml);
                        result.Artifacts.Add(writtenAbs);
                    }

                    if (needAi)
                    {
                        summaries.Add(HmiMlAiSummarizer.SummarizeScreenXml(xmlContent, kind, folderPath, needRaw ? relXml : null));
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
                    ExportHmiScreenFolderRecursive(disc, sub, kind, itemsProp, baseDir, next, hmiRootAbs, hmiRootRel, needRaw, needAi, summaries, devEntry, index, result);
                }
            }
        }
    }
}
