using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Cax;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>Scope 'cax' of the export: one AutomationML file for the project or for a single selected device.</summary>
    internal static class CaxScopeExporter
    {
        public static void Export(
            Project project, TopologySnapshot snapshot, List<DiscoveredDevice> matched, string outputDirectory, ExportIndexReport index, ToolResult result)
        {
            bool singleDevice = matched.Count == 1 && matched.Count < snapshot.Devices.Count;
            string subject = singleDevice ? matched[0].Info.Name : project.Name;
            string baseName = SanitizeSegment(subject);
            string directory = Path.Combine(outputDirectory, "cax");
            string log = Path.Combine(directory, baseName + ".export.log");

            void Skip(string item, string reason) =>
                index.Skipped.Add(new ExportSkippedItem { Device = subject, Scope = "cax", Item = item, Reason = reason });

            try
            {
                CaxOperationSummary summary = CaxService.ExportProject(
                    project, Path.Combine(directory, baseName + ".aml"), singleDevice ? subject : null, log);
                string errors = string.Join(" | ", summary.Errors);

                if (!summary.Succeeded && !summary.PartialSuccess)
                {
                    Skip(baseName + ".aml", errors.Length > 0 ? errors : $"CaxProvider.Export returned false. See {log}");
                    return;
                }

                index.CaxFile = $"cax/{baseName}.aml";
                index.CaxLogFile = $"cax/{baseName}.export.log";
                if (File.Exists(summary.AmlFile)) result.Artifacts.Add(summary.AmlFile);
                if (File.Exists(log)) result.Artifacts.Add(log);

                if (summary.PartialSuccess)
                    Skip(baseName + ".aml (partial)", errors.Length > 0 ? errors : $"Partial CAx export; see {log}");
            }
            catch (Exception ex)
            {
                Skip(baseName + ".aml", ex.Message);
            }
        }
    }
}
