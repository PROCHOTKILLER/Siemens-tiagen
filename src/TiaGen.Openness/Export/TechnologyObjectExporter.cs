using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Siemens.Engineering;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    internal static class TechnologyObjectExporter
    {
        public static void ExportTechnologyObjects(
            DiscoveredDevice disc,
            string plcRootAbs,
            string plcRootRel,
            bool needRaw,
            bool needAi,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            object toGroup = disc.PlcSoftware.GetType().GetProperty("TechnologicalObjectGroup")?.GetValue(disc.PlcSoftware, null);
            if (toGroup == null) return;

            var aiSummaries = new List<AiBlockSummary>();
            int beforeCount = index.Stats.ExportedTechnologyObjects;

            ExportTechGroupRecursive(
                toGroup,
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

            if (needAi && index.Stats.ExportedTechnologyObjects > beforeCount)
            {
                Directory.CreateDirectory(plcRootAbs);
                string sumPath = Path.Combine(plcRootAbs, "technology-objects-summary.json");
                WriteJson(sumPath, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["technologyObjects"] = aiSummaries
                });
                devEntry.Files.Add($"{plcRootRel}/technology-objects-summary.json");
                result.Artifacts.Add(sumPath);
            }
        }

        private static void ExportTechGroupRecursive(
            object group,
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
            var items = group.GetType().GetProperty("TechnologicalObjects")?.GetValue(group, null) as IEnumerable;
            if (items != null)
            {
                foreach (object to in items)
                {
                    string name = to.GetType().GetProperty("Name")?.GetValue(to, null)?.ToString() ?? "TechObj";
                    string relDir = string.IsNullOrEmpty(groupPath) ? "technology-objects" : $"technology-objects/{SanitizeRelPath(groupPath)}";
                    string fileName = SanitizeSegment(name) + ".xml";
                    string relXml = $"{plcRootRel}/{relDir}/{fileName}";
                    string targetXml = needRaw
                        ? Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar), fileName)
                        : Path.Combine(Path.GetTempPath(), $"tiagen-to-{Guid.NewGuid():N}.xml");

                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(targetXml));
                        if (File.Exists(targetXml)) File.Delete(targetXml);

                        MethodInfo exportMethod = to.GetType().GetMethod("Export", new[] { typeof(FileInfo), typeof(ExportOptions) });
                        if (exportMethod == null)
                            throw new NotSupportedException($"Technology object '{name}' does not support XML Export.");

                        exportMethod.Invoke(to, new object[] { new FileInfo(targetXml), ExportOptions.WithDefaults });
                        index.Stats.ExportedTechnologyObjects++;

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
                    catch (TargetInvocationException tie)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = deviceName,
                            Scope = "technology-objects",
                            Item = string.IsNullOrEmpty(groupPath) ? name : $"{groupPath}/{name}",
                            Reason = tie.InnerException?.Message ?? tie.Message
                        });
                    }
                    catch (Exception ex)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = deviceName,
                            Scope = "technology-objects",
                            Item = string.IsNullOrEmpty(groupPath) ? name : $"{groupPath}/{name}",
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
            }

            var subGroups = group.GetType().GetProperty("Groups")?.GetValue(group, null) as IEnumerable;
            if (subGroups != null)
            {
                foreach (object sub in subGroups)
                {
                    string subName = sub.GetType().GetProperty("Name")?.GetValue(sub, null)?.ToString() ?? "Group";
                    string next = string.IsNullOrEmpty(groupPath) ? subName : $"{groupPath}/{subName}";
                    ExportTechGroupRecursive(sub, next, deviceName, plcRootAbs, plcRootRel, needRaw, needAi, aiSummaries, devEntry, index, result);
                }
            }
        }
    }
}
