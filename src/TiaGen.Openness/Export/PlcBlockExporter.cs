using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Siemens.Engineering;
using Siemens.Engineering.SW.Blocks;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    internal static class PlcBlockExporter
    {
        public static void ExportProgramBlocks(
            DiscoveredDevice disc,
            ExportRequest request,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            Directory.CreateDirectory(plcRootAbs);
            var aiSummaries = new List<AiBlockSummary>();

            ExportBlocksRecursive(
                disc.PlcSoftware.BlockGroup,
                string.Empty,
                disc.Info.Name,
                request,
                plcRootAbs,
                plcRootRel,
                needRaw,
                needAi,
                aiSummaries,
                devEntry,
                index,
                result);

            if (request.IncludeSystemBlocks)
            {
                var sysGroups = disc.PlcSoftware.BlockGroup.GetType()
                    .GetProperty("SystemBlockGroups")?.GetValue(disc.PlcSoftware.BlockGroup, null) as IEnumerable;
                if (sysGroups != null)
                {
                    foreach (object sg in sysGroups)
                    {
                        if (sg is PlcBlockGroup pbg)
                        {
                            string sgName = pbg.GetType().GetProperty("Name")?.GetValue(pbg, null)?.ToString() ?? "SystemBlocks";
                            ExportBlocksRecursive(
                                pbg,
                                $"_SystemBlocks/{sgName}",
                                disc.Info.Name,
                                request,
                                plcRootAbs,
                                plcRootRel,
                                needRaw,
                                needAi,
                                aiSummaries,
                                devEntry,
                                index,
                                result);
                        }
                    }
                }
            }

            if (needAi)
            {
                string sumPath = Path.Combine(plcRootAbs, "blocks-summary.json");
                WriteJson(sumPath, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["blocks"] = aiSummaries
                });
                devEntry.Files.Add($"{plcRootRel}/blocks-summary.json");
                result.Artifacts.Add(sumPath);
            }
        }

        private static void ExportBlocksRecursive(
            PlcBlockGroup group,
            string groupPath,
            string deviceName,
            ExportRequest request,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            List<AiBlockSummary> aiSummaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            foreach (PlcBlock block in group.Blocks)
            {
                if (!ExportSelector.MatchesBlock(groupPath, block.Name, request))
                    continue;

                string relDir = string.IsNullOrEmpty(groupPath) ? "blocks" : $"blocks/{SanitizeRelPath(groupPath)}";
                string fileName = SanitizeSegment(block.Name) + ".xml";
                string relXml = $"{plcRootRel}/{relDir}/{fileName}";
                string targetXml = needRaw
                    ? Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName)
                    : Path.Combine(Path.GetTempPath(), $"tiagen-blk-{Guid.NewGuid():N}.xml");

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(targetXml));
                    if (File.Exists(targetXml)) File.Delete(targetXml);

                    block.Export(new FileInfo(targetXml), ExportOptions.WithDefaults);
                    index.Stats.ExportedBlocks++;

                    if (needAi)
                    {
                        string xmlContent = File.ReadAllText(targetXml, Encoding.UTF8);
                        aiSummaries.Add(SimaticMlAiSummarizer.SummarizeXml(xmlContent, groupPath, needRaw ? relXml : null));
                    }

                    if (needRaw)
                    {
                        devEntry.Files.Add(relXml);
                        result.Artifacts.Add(targetXml);
                    }
                }
                catch (Exception ex)
                {
                    index.Skipped.Add(new ExportSkippedItem
                    {
                        Device = deviceName,
                        Scope = "program-blocks",
                        Item = string.IsNullOrEmpty(groupPath) ? block.Name : $"{groupPath}/{block.Name}",
                        Reason = ex.Message
                    });
                }
                finally
                {
                    if (!needRaw && File.Exists(targetXml))
                    {
                        try { File.Delete(targetXml); } catch { }
                    }
                }
            }

            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(groupPath) ? sub.Name : $"{groupPath}/{sub.Name}";
                ExportBlocksRecursive(sub, next, deviceName, request, plcRootAbs, plcRootRel, needRaw, needAi, aiSummaries, devEntry, index, result);
            }
        }
    }
}
