using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.MC.Drives;
using Siemens.Engineering.MC.Drives.DFI;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;

namespace TiaGen.Openness.Export
{
    internal static class HmiAndDriveExporters
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore
        };

        // Curated commissioning parameters always highlighted in drive summary (SINAMICS G120/G120C/S120)
        private static readonly HashSet<int> KeyDriveParameterNumbers = new HashSet<int>
        {
            10, 100, 300, 304, 305, 307, 308, 310, 311, 340,
            640, 700, 922, 1000, 1080, 1082, 1120, 1121, 1135, 1300,
            2000, 2001, 2002, 2003, 2051, 2079, 2080, 2090, 8921, 8922, 8923, 8924, 8925
        };

        // ===================================================================
        // HMI Exporter (WinCC Comfort / Advanced HmiTarget)
        // ===================================================================
        public static void ExportHmiDevice(
            DiscoveredDevice disc,
            ExportRequest request,
            string absOut,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            object hmi = disc.HmiSoftware;
            if (hmi == null) return;

            string devSafe = SanitizeSegment(disc.Info.Name);
            string hmiRootRel = $"hmi/{devSafe}";
            string hmiRootAbs = Path.Combine(absOut, "hmi", devSafe);

            if (IsUnifiedHmi(hmi))
            {
                ExportUnifiedHmiDevice(disc, hmi, request, hmiRootAbs, hmiRootRel, devEntry, index, result);
                return;
            }

            if (request.ExportHmiConnections)
            {
                ExportHmiConnections(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
            }

            if (request.ExportHmiTags)
            {
                ExportHmiTags(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
            }

            if (request.ExportHmiScreens)
            {
                ExportHmiScreens(disc, hmi, hmiRootAbs, hmiRootRel, needRaw, needAi, devEntry, index, result);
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

        private static void ExportHmiTags(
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

            // Include DefaultTagTable explicitly if present on TagSystemFolder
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

        private static void ExportHmiScreens(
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

        // ===================================================================
        // VFD / SINAMICS Startdrive Exporter (DriveObjectContainer)
        // ===================================================================
        public static void ExportVfdDevice(
            DiscoveredDevice disc,
            ExportRequest request,
            string absOut,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            if (!request.ExportDriveParams) return;

            string devSafe = SanitizeSegment(disc.Info.Name);
            string drvRootRel = $"drives/{devSafe}";
            string drvRootAbs = Path.Combine(absOut, "drives", devSafe);
            Directory.CreateDirectory(drvRootAbs);

            var driveObjectsOut = new List<Dictionary<string, object>>();
            int doIndex = 1;

            foreach (DriveObjectContainer container in disc.DriveContainers)
            {
                string ownerName = (container.Parent as DeviceItem)?.Name ?? disc.Info.Name;
                foreach (DriveObject drv in container.DriveObjects)
                {
                    string drvName = ProjectTopologyService.ResolveDriveObjectName(drv, ownerName, doIndex++);
                    index.Stats.ExportedDriveObjects++;

                    var telegramsOut = new List<Dictionary<string, object>>();
                    try
                    {
                        foreach (Telegram tg in drv.Telegrams)
                        {
                            var addrsOut = new List<Dictionary<string, object>>();
                            if (tg.Addresses != null)
                            {
                                foreach (Address addr in tg.Addresses)
                                {
                                    addrsOut.Add(new Dictionary<string, object>
                                    {
                                        ["ioType"] = addr.IoType.ToString(),
                                        ["startAddress"] = addr.StartAddress,
                                        ["lengthBits"] = addr.Length
                                    });
                                }
                            }

                            telegramsOut.Add(new Dictionary<string, object>
                            {
                                ["telegramNumber"] = tg.TelegramNumber,
                                ["type"] = tg.Type.ToString(),
                                ["pkw"] = tg.PKW,
                                ["addresses"] = addrsOut
                            });
                        }
                    }
                    catch (Exception tgEx)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = disc.Info.Name,
                            Scope = "drive-params",
                            Item = $"{drvName}/Telegrams",
                            Reason = tgEx.Message
                        });
                    }

                    string driveObjType = null;
                    try
                    {
                        DriveFunctionInterface dfi = drv.GetService<DriveFunctionInterface>();
                        driveObjType = dfi?.DriveObjectFunctions?.DriveObjectTypeHandler?.CurrentDriveObjectType?.Name;
                    }
                    catch { }

                    var keyParams = new List<Dictionary<string, object>>();
                    var allParams = new List<Dictionary<string, object>>();

                    try
                    {
                        foreach (DriveParameter p in drv.Parameters)
                        {
                            string pName = null;
                            int pNumber = 0;
                            try
                            {
                                pName = p.Name;
                                pNumber = p.Number;
                            }
                            catch { continue; }

                            bool isReadOnly = !string.IsNullOrEmpty(pName) &&
                                              pName.StartsWith("r", StringComparison.OrdinalIgnoreCase);

                            if (isReadOnly && !request.IncludeReadOnlyDriveParams)
                                continue;

                            object rawVal = null;
                            string unit = null;
                            string text = null;
                            try { rawVal = SanitizeDriveValue(p.Value); } catch { }
                            try { unit = p.Unit; } catch { }
                            try { text = p.ParameterText; } catch { }

                            var pEntry = new Dictionary<string, object>
                            {
                                ["name"] = pName,
                                ["number"] = pNumber,
                                ["value"] = rawVal
                            };
                            if (!string.IsNullOrWhiteSpace(unit)) pEntry["unit"] = unit;
                            if (!string.IsNullOrWhiteSpace(text)) pEntry["text"] = text;

                            allParams.Add(pEntry);
                            index.Stats.ExportedDriveParameters++;

                            if (KeyDriveParameterNumbers.Contains(pNumber))
                                keyParams.Add(pEntry);
                        }
                    }
                    catch (Exception pEx)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = disc.Info.Name,
                            Scope = "drive-params",
                            Item = $"{drvName}/Parameters",
                            Reason = pEx.Message
                        });
                    }

                    driveObjectsOut.Add(new Dictionary<string, object>
                    {
                        ["name"] = drvName,
                        ["driveObjectType"] = driveObjType,
                        ["telegrams"] = telegramsOut,
                        ["keyParameters"] = keyParams,
                        ["parametersCount"] = allParams.Count,
                        ["parameters"] = allParams
                    });
                }
            }

            if (driveObjectsOut.Count == 0)
            {
                devEntry.Notes.Add($"No Startdrive DriveObjectContainer found on '{disc.Info.Name}'; exported hardware/IO topology metadata only (GSD/GSDML device).");
            }

            string driveFile = Path.Combine(drvRootAbs, "drive-params.json");
            WriteJson(driveFile, new Dictionary<string, object>
            {
                ["device"] = disc.Info.Name,
                ["typeIdentifier"] = disc.Info.TypeIdentifier,
                ["ip"] = disc.Info.Ip,
                ["ioSystem"] = disc.Info.IoSystem,
                ["ioController"] = disc.Info.IoController,
                ["ioAddresses"] = disc.Info.IoAddresses,
                ["driveObjects"] = driveObjectsOut
            });

            devEntry.Files.Add($"{drvRootRel}/drive-params.json");
            result.Artifacts.Add(driveFile);
        }

        // ===================================================================
        // Helpers
        // ===================================================================
        private static string TryExportObjectToXml(
            object engObj,
            string rawTargetAbs,
            string deviceName,
            string scope,
            string itemLabel,
            ExportIndexReport index,
            out string writtenRawPath)
        {
            writtenRawPath = null;
            string targetFile = rawTargetAbs ?? Path.Combine(Path.GetTempPath(), $"tiagen-hmi-{Guid.NewGuid():N}.xml");

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(targetFile));
                if (File.Exists(targetFile)) File.Delete(targetFile);

                MethodInfo exportMethod = engObj.GetType().GetMethod("Export", new[] { typeof(FileInfo), typeof(ExportOptions) });
                if (exportMethod == null)
                    throw new NotSupportedException($"Object '{itemLabel}' ({engObj.GetType().Name}) does not expose Export(FileInfo, ExportOptions).");

                exportMethod.Invoke(engObj, new object[] { new FileInfo(targetFile), ExportOptions.WithDefaults });
                string content = File.ReadAllText(targetFile, Encoding.UTF8);

                if (rawTargetAbs != null)
                    writtenRawPath = targetFile;

                return content;
            }
            catch (TargetInvocationException tie)
            {
                index.Skipped.Add(new ExportSkippedItem
                {
                    Device = deviceName,
                    Scope = scope,
                    Item = itemLabel,
                    Reason = tie.InnerException?.Message ?? tie.Message
                });
                return null;
            }
            catch (Exception ex)
            {
                index.Skipped.Add(new ExportSkippedItem
                {
                    Device = deviceName,
                    Scope = scope,
                    Item = itemLabel,
                    Reason = ex.Message
                });
                return null;
            }
            finally
            {
                if (rawTargetAbs == null && File.Exists(targetFile))
                {
                    try { File.Delete(targetFile); } catch { }
                }
            }
        }

        private static bool IsUnifiedHmi(object hmi)
        {
            Type t = hmi.GetType();
            return string.Equals(t.Name, "HmiSoftware", StringComparison.OrdinalIgnoreCase) ||
                   (t.FullName != null && t.FullName.IndexOf("HmiUnified", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// Reflection-based exporter for WinCC Unified (Siemens.Engineering.HmiUnified.HmiSoftware).
        /// Works across TIA V17/V18/V19 without requiring WinCC Unified assemblies at compile time.
        /// </summary>
        private static void ExportUnifiedHmiDevice(
            DiscoveredDevice disc,
            object hmi,
            ExportRequest request,
            string hmiRootAbs,
            string hmiRootRel,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            Directory.CreateDirectory(hmiRootAbs);
            Type t = hmi.GetType();

            // 1. Connections
            if (request.ExportHmiConnections)
            {
                var conns = t.GetProperty("Connections")?.GetValue(hmi, null) as IEnumerable;
                if (conns != null)
                {
                    var items = new List<Dictionary<string, object>>();
                    foreach (object c in conns)
                    {
                        var entry = ReadSimpleAttributes(c, new[]
                        {
                            "Name", "CommunicationDriver", "Partner", "Station", "Node", "Disabled", "Comment"
                        });
                        items.Add(entry);
                        index.Stats.ExportedHmiConnections++;
                    }
                    string path = Path.Combine(hmiRootAbs, "hmi-connections.json");
                    WriteJson(path, new Dictionary<string, object>
                    {
                        ["device"] = disc.Info.Name,
                        ["runtimeType"] = "WinCCUnified",
                        ["connections"] = items
                    });
                    devEntry.Files.Add($"{hmiRootRel}/hmi-connections.json");
                    result.Artifacts.Add(path);
                }
            }

            // 2. Tags & TagTables
            if (request.ExportHmiTags)
            {
                var tablesOut = new List<Dictionary<string, object>>();
                var tagTables = t.GetProperty("TagTables")?.GetValue(hmi, null) as IEnumerable;
                if (tagTables != null)
                {
                    foreach (object tbl in tagTables)
                    {
                        string tblName = GetPropString(tbl, "Name") ?? "TagTable";
                        index.Stats.ExportedHmiTagTables++;
                        var tagsOut = ExtractUnifiedTags(tbl.GetType().GetProperty("Tags")?.GetValue(tbl, null) as IEnumerable, index);
                        tablesOut.Add(new Dictionary<string, object>
                        {
                            ["name"] = tblName,
                            ["tags"] = tagsOut
                        });
                    }
                }

                // Include root-level Tags if exposed directly on HmiSoftware
                var rootTags = ExtractUnifiedTags(t.GetProperty("Tags")?.GetValue(hmi, null) as IEnumerable, index);
                if (rootTags.Count > 0 && tablesOut.Count == 0)
                {
                    index.Stats.ExportedHmiTagTables++;
                    tablesOut.Add(new Dictionary<string, object>
                    {
                        ["name"] = "DefaultTagTable",
                        ["tags"] = rootTags
                    });
                }

                string path = Path.Combine(hmiRootAbs, "hmi-tags.json");
                WriteJson(path, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["runtimeType"] = "WinCCUnified",
                    ["tagTables"] = tablesOut
                });
                devEntry.Files.Add($"{hmiRootRel}/hmi-tags.json");
                result.Artifacts.Add(path);
            }

            // 3. Screens
            if (request.ExportHmiScreens)
            {
                var screens = t.GetProperty("Screens")?.GetValue(hmi, null) as IEnumerable;
                if (screens != null)
                {
                    var scrOut = new List<Dictionary<string, object>>();
                    foreach (object scr in screens)
                    {
                        var entry = ReadSimpleAttributes(scr, new[]
                        {
                            "Name", "ScreenNumber", "DisplayName", "Width", "Height"
                        });

                        var screenItems = scr.GetType().GetProperty("ScreenItems")?.GetValue(scr, null) as IEnumerable;
                        if (screenItems != null)
                        {
                            var itemList = new List<Dictionary<string, object>>();
                            foreach (object si in screenItems)
                            {
                                var siDict = ReadSimpleAttributes(si, new[] { "Name", "Text", "ProcessValue" });
                                siDict["type"] = si.GetType().Name;
                                itemList.Add(siDict);
                            }
                            entry["screenItemsCount"] = itemList.Count;
                            entry["screenItems"] = itemList;
                        }

                        scrOut.Add(entry);
                        index.Stats.ExportedHmiScreens++;
                    }

                    string path = Path.Combine(hmiRootAbs, "hmi-screens.json");
                    WriteJson(path, new Dictionary<string, object>
                    {
                        ["device"] = disc.Info.Name,
                        ["runtimeType"] = "WinCCUnified",
                        ["screens"] = scrOut
                    });
                    devEntry.Files.Add($"{hmiRootRel}/hmi-screens.json");
                    result.Artifacts.Add(path);
                }
            }

            // 4. Alarms (DiscreteAlarms + AnalogAlarms)
            if (request.ExportHmiAlarms)
            {
                var discrete = ExtractUnifiedAlarms(t.GetProperty("DiscreteAlarms")?.GetValue(hmi, null) as IEnumerable, "Discrete", index);
                var analog = ExtractUnifiedAlarms(t.GetProperty("AnalogAlarms")?.GetValue(hmi, null) as IEnumerable, "Analog", index);

                if (discrete.Count > 0 || analog.Count > 0)
                {
                    string path = Path.Combine(hmiRootAbs, "hmi-alarms.json");
                    WriteJson(path, new Dictionary<string, object>
                    {
                        ["device"] = disc.Info.Name,
                        ["runtimeType"] = "WinCCUnified",
                        ["discreteAlarms"] = discrete,
                        ["analogAlarms"] = analog
                    });
                    devEntry.Files.Add($"{hmiRootRel}/hmi-alarms.json");
                    result.Artifacts.Add(path);
                }
            }

            // 5. Scripts / ScriptModules
            if (request.ExportHmiScripts)
            {
                var scripts = (t.GetProperty("Scripts")?.GetValue(hmi, null)
                    ?? t.GetProperty("ScriptModules")?.GetValue(hmi, null)) as IEnumerable;
                if (scripts != null)
                {
                    var scriptOut = new List<Dictionary<string, object>>();
                    foreach (object sc in scripts)
                    {
                        var entry = ReadSimpleAttributes(sc, new[] { "Name", "GlobalDefinitionArea", "ScriptCode", "Code" });
                        scriptOut.Add(entry);
                        index.Stats.ExportedHmiScripts++;
                    }
                    if (scriptOut.Count > 0)
                    {
                        string path = Path.Combine(hmiRootAbs, "hmi-scripts.json");
                        WriteJson(path, new Dictionary<string, object>
                        {
                            ["device"] = disc.Info.Name,
                            ["runtimeType"] = "WinCCUnified",
                            ["scripts"] = scriptOut
                        });
                        devEntry.Files.Add($"{hmiRootRel}/hmi-scripts.json");
                        result.Artifacts.Add(path);
                    }
                }
            }

            // 6. TextLists
            if (request.ExportHmiTextLists)
            {
                var textLists = t.GetProperty("TextLists")?.GetValue(hmi, null) as IEnumerable;
                if (textLists != null)
                {
                    var tlOut = new List<Dictionary<string, object>>();
                    foreach (object tl in textLists)
                    {
                        tlOut.Add(ReadSimpleAttributes(tl, new[] { "Name", "Comment" }));
                        index.Stats.ExportedHmiTextLists++;
                    }
                    if (tlOut.Count > 0)
                    {
                        string path = Path.Combine(hmiRootAbs, "hmi-textlists.json");
                        WriteJson(path, new Dictionary<string, object>
                        {
                            ["device"] = disc.Info.Name,
                            ["runtimeType"] = "WinCCUnified",
                            ["textLists"] = tlOut
                        });
                        devEntry.Files.Add($"{hmiRootRel}/hmi-textlists.json");
                        result.Artifacts.Add(path);
                    }
                }
            }
        }

        private static List<Dictionary<string, object>> ExtractUnifiedTags(IEnumerable tags, ExportIndexReport index)
        {
            var list = new List<Dictionary<string, object>>();
            if (tags == null) return list;

            foreach (object tag in tags)
            {
                var entry = ReadSimpleAttributes(tag, new[]
                {
                    "Name", "DataType", "Connection", "PlcTag", "PlcName", "Address",
                    "AcquisitionCycle", "AcquisitionMode", "StartValue", "Comment"
                });
                list.Add(entry);
                index.Stats.ExportedHmiTags++;
            }
            return list;
        }

        private static List<Dictionary<string, object>> ExtractUnifiedAlarms(IEnumerable alarms, string kind, ExportIndexReport index)
        {
            var list = new List<Dictionary<string, object>>();
            if (alarms == null) return list;

            foreach (object al in alarms)
            {
                var entry = ReadSimpleAttributes(al, new[]
                {
                    "Name", "ID", "AlarmClass", "RaisedStateTag", "TriggerTag", "TriggerBit",
                    "Limit", "Condition", "EventText", "InfoText", "Priority"
                });
                entry["kind"] = kind;
                list.Add(entry);
                index.Stats.ExportedHmiAlarms++;
            }
            return list;
        }

        private static Dictionary<string, object> ReadSimpleAttributes(object obj, string[] candidateNames)
        {
            var dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (obj == null) return dict;

            Type t = obj.GetType();
            IEngineeringObject eng = obj as IEngineeringObject;

            foreach (string name in candidateNames)
            {
                object val = null;
                try
                {
                    PropertyInfo p = t.GetProperty(name);
                    if (p != null && p.GetIndexParameters().Length == 0)
                        val = p.GetValue(obj, null);
                }
                catch { }

                if (val == null && eng != null)
                {
                    try { val = eng.GetAttribute(name); } catch { }
                }

                if (val != null)
                {
                    object safe = SanitizeDriveValue(val);
                    string s = safe?.ToString();
                    if (!string.IsNullOrWhiteSpace(s))
                        dict[name] = safe;
                }
            }

            return dict;
        }

        private static object SanitizeDriveValue(object val)
        {
            if (val == null) return null;
            if (val is string || val is bool || val is byte || val is sbyte ||
                val is short || val is ushort || val is int || val is uint ||
                val is long || val is ulong || val is float || val is double || val is decimal)
                return val;

            if (val is DriveParameter dp)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(dp.Name)) return dp.Name;
                    return "p" + dp.Number;
                }
                catch { return dp.ToString(); }
            }

            if (val is Enum) return val.ToString();

            if (val is IEngineeringObject engObj)
                return GetPropString(engObj, "Name") ?? engObj.ToString();

            if (val is IEnumerable en)
            {
                var items = new List<object>();
                foreach (object item in en)
                    items.Add(SanitizeDriveValue(item));
                return items;
            }

            return val.ToString();
        }

        private static string GetPropString(object obj, string propName)
        {
            return obj?.GetType().GetProperty(propName)?.GetValue(obj, null)?.ToString();
        }

        private static void WriteJson(string path, object payload)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonConvert.SerializeObject(payload, JsonSettings) + "\n", Utf8NoBom);
        }

        private static string SanitizeRelPath(string slashPath)
        {
            var segs = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(SanitizeSegment);
            return string.Join("/", segs);
        }

        private static string SanitizeSegment(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Unnamed";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0)
                    chars[i] = '_';
            }
            return new string(chars);
        }
    }
}
