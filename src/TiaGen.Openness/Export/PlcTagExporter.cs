using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.SW.Tags;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    internal static class PlcTagExporter
    {
        public static void ExportPlcTags(
            DiscoveredDevice disc,
            string plcRootAbs,
            string plcRootRel,
            bool exportRawXml,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            Directory.CreateDirectory(plcRootAbs);
            var tablesList = new List<Dictionary<string, object>>();

            CollectTagTablesRecursive(
                disc.PlcSoftware.TagTableGroup,
                string.Empty,
                disc.Info.Name,
                plcRootAbs,
                plcRootRel,
                exportRawXml,
                tablesList,
                devEntry,
                index,
                result);

            string jsonPath = Path.Combine(plcRootAbs, "plc-tags.json");
            WriteJson(jsonPath, new Dictionary<string, object>
            {
                ["device"] = disc.Info.Name,
                ["tagTables"] = tablesList
            });
            devEntry.Files.Add($"{plcRootRel}/plc-tags.json");
            result.Artifacts.Add(jsonPath);
        }

        private static void CollectTagTablesRecursive(
            PlcTagTableGroup group,
            string groupPath,
            string deviceName,
            string plcRootAbs,
            string plcRootRel,
            bool exportRawXml,
            List<Dictionary<string, object>> tablesList,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            foreach (PlcTagTable table in group.TagTables)
            {
                var tags = new List<Dictionary<string, object>>();
                foreach (PlcTag tag in table.Tags)
                {
                    var tObj = new Dictionary<string, object>
                    {
                        ["name"] = tag.Name,
                        ["dataType"] = tag.DataTypeName,
                        ["address"] = tag.LogicalAddress
                    };

                    var comment = ReadMultilingualText(tag.Comment);
                    if (comment != null) tObj["comment"] = comment;
                    tags.Add(tObj);
                }

                var constants = new List<Dictionary<string, object>>();
                foreach (PlcUserConstant c in table.UserConstants)
                {
                    constants.Add(new Dictionary<string, object>
                    {
                        ["name"] = c.Name,
                        ["dataType"] = ProjectTopologyService.TryGetAttributeString(c, "DataTypeName"),
                        ["value"] = ProjectTopologyService.TryGetAttributeString(c, "Value")
                    });
                }

                tablesList.Add(new Dictionary<string, object>
                {
                    ["name"] = table.Name,
                    ["group"] = groupPath,
                    ["tags"] = tags,
                    ["constants"] = constants
                });

                index.Stats.ExportedTagTables++;
                index.Stats.ExportedTags += tags.Count;

                if (exportRawXml)
                {
                    try
                    {
                        string relDir = string.IsNullOrEmpty(groupPath) ? "tag-tables" : $"tag-tables/{SanitizeRelPath(groupPath)}";
                        string dirAbs = Path.Combine(plcRootAbs, relDir.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(dirAbs);

                        string fileName = SanitizeSegment(table.Name) + ".xml";
                        string fileAbs = Path.Combine(dirAbs, fileName);
                        if (File.Exists(fileAbs)) File.Delete(fileAbs);
                        table.Export(new FileInfo(fileAbs), ExportOptions.WithDefaults);

                        devEntry.Files.Add($"{plcRootRel}/{relDir}/{fileName}");
                        result.Artifacts.Add(fileAbs);
                    }
                    catch (Exception ex)
                    {
                        index.Skipped.Add(new ExportSkippedItem
                        {
                            Device = deviceName,
                            Scope = "plc-tags",
                            Item = table.Name,
                            Reason = ex.Message
                        });
                    }
                }
            }

            foreach (PlcTagTableUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(groupPath) ? sub.Name : $"{groupPath}/{sub.Name}";
                CollectTagTablesRecursive(sub, next, deviceName, plcRootAbs, plcRootRel, exportRawXml, tablesList, devEntry, index, result);
            }
        }

        private static Dictionary<string, string> ReadMultilingualText(MultilingualText text)
        {
            if (text == null || text.Items == null) return null;
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (MultilingualTextItem item in text.Items)
            {
                string culture = item.Language?.Culture?.Name;
                if (!string.IsNullOrEmpty(culture) && !string.IsNullOrWhiteSpace(item.Text))
                    dict[culture] = item.Text;
            }
            return dict.Count > 0 ? dict : null;
        }
    }
}
