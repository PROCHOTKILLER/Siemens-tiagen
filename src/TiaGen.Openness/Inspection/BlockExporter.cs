using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using TiaGen.Core.Export;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Export;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Inspection
{
    /// <summary>
    /// Exports the PLC blocks (LAD, FBD, SCL, DB, OB) of a project into SimaticML files that keep the PLC folder structure.
    /// </summary>
    public sealed class BlockExporter
    {
        public ToolResult ExportBlocks(string projectPath, string outputDir, bool attachRunning)
        {
            return ProjectOperation.Run("export-blocks", projectPath, attachRunning, (session, handle, result) =>
            {
                string root = Path.GetFullPath(outputDir);
                var exported = new List<string>();
                var skipped = new List<Dictionary<string, string>>();
                var plcExecutor = new PlcSoftwareExecutor();

                foreach (DiscoveredDevice found in ProjectTopologyService.EnumerateAllDevices(handle.Project))
                {
                    PlcSoftware plc = plcExecutor.FindPlcSoftware(found.Device);
                    if (plc == null) continue;

                    ExportGroup(plc.BlockGroup, Path.Combine(root, ExportHelpers.SanitizeSegment(found.Device.Name)), exported, skipped);
                    SoftwareUnitWarnings.Add(found.Device.Name, PlcTopologyReader.ReadSoftwareUnitNames(plc), result.Diagnostics);
                }

                result.Artifacts.AddRange(exported);
                result.Data["projectName"] = handle.Project.Name;
                result.Data["outputDirectory"] = root;
                result.Data["exportedCount"] = exported.Count;
                result.Data["skipped"] = skipped;
                if (skipped.Count > 0)
                {
                    result.Diagnostics.Add(new DiagnosticIssue
                    {
                        Code = "EXPORT_BLOCKS_SKIPPED",
                        Severity = DiagnosticSeverity.Warning,
                        Message = TextFormat.Format(OpennessText.Export_BlocksNotExported, skipped.Count),
                        Details = skipped.Select(s => $"{s["block"]}: {s["reason"]}").ToList()
                    });
                }
            });
        }

        private static void ExportGroup(PlcBlockGroup group, string directory, List<string> exported, List<Dictionary<string, string>> skipped)
        {
            Directory.CreateDirectory(directory);
            foreach (PlcBlock block in group.Blocks)
            {
                string file = Path.Combine(directory, ExportHelpers.SanitizeSegment(block.Name) + ".xml");
                try
                {
                    ExportHelpers.ExportReplacing(file, target => block.Export(target, ExportOptions.WithDefaults));
                    exported.Add(file);
                }
                catch (Exception ex)
                {
                    skipped.Add(new Dictionary<string, string>
                    {
                        ["block"] = block.Name,
                        ["language"] = block.ProgrammingLanguage.ToString(),
                        ["reason"] = ex.Message
                    });
                }
            }

            foreach (PlcBlockUserGroup sub in group.Groups)
                ExportGroup(sub, Path.Combine(directory, ExportHelpers.SanitizeSegment(sub.Name)), exported, skipped);
        }
    }
}
