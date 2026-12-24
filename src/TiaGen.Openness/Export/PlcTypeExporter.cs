using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Siemens.Engineering;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    internal static class PlcTypeExporter
    {
        public static void ExportPlcTypes(
            DiscoveredDevice disc,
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

            ExportTypesRecursive(
                disc.PlcSoftware.TypeGroup,
                string.Empty,
                disc.Info.Name,
                plcRootAbs,
                plcRootRel,
                needRaw,
                needAi,
                aiSummaries,
                devEntry,
                index,
                result);

            if (needAi)
            {
                string sumPath = Path.Combine(plcRootAbs, "types-summary.json");
                WriteJson(sumPath, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["types"] = aiSummaries
                });
                devEntry.Files.Add($"{plcRootRel}/types-summary.json");
                result.Artifacts.Add(sumPath);
            }
        }

        private static void ExportTypesRecursive(
            PlcTypeGroup group,
            string groupPath,
            string deviceName,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            List<AiBlockSummary> aiSummaries,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            foreach (PlcType plcType in group.Types)
            {
                string relDir = string.IsNullOrEmpty(groupPath) ? "types" : $"types/{SanitizeRelPath(groupPath)}";
                string fileName = SanitizeSegment(plcType.Name) + ".xml";
                string relXml = $"{plcRootRel}/{relDir}/{fileName}";
                string targetXml = needRaw
                    ? Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName)
                    : Path.Combine(Path.GetTempPath(), $"tiagen-type-{Guid.NewGuid():N}.xml");

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(targetXml));
                    if (File.Exists(targetXml)) File.Delete(targetXml);

                    plcType.Export(new FileInfo(targetXml), ExportOptions.WithDefaults);
                    index.Stats.ExportedTypes++;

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
                        Scope = "plc-types",
                        Item = string.IsNullOrEmpty(groupPath) ? plcType.Name : $"{groupPath}/{plcType.Name}",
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

            foreach (PlcTypeUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(groupPath) ? sub.Name : $"{groupPath}/{sub.Name}";
                ExportTypesRecursive(sub, next, deviceName, plcRootAbs, plcRootRel, needRaw, needAi, aiSummaries, devEntry, index, result);
            }
        }
    }
}
