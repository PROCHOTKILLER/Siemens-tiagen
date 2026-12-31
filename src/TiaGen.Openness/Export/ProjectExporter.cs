using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using TiaGen.Core.Export;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Inspection;
using TiaGen.Openness.Session;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    /// <summary>Exports selected parts of a project to files. The project itself is never saved.</summary>
    public sealed class ProjectExporter
    {
        public ToolResult Export(ExportRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ExportSelector.NormalizeScopes(request);

            return ProjectOperation.Run("export", request.ProjectPath, request.AttachRunning,
                (session, handle, result) => ExportOpened(handle.Project, request, result));
        }

        private static void ExportOpened(Project project, ExportRequest request, ToolResult result)
        {
            string root = Path.GetFullPath(request.OutputDirectory);
            Directory.CreateDirectory(root);

            TopologySnapshot snapshot = ProjectTopologyService.AnalyzeProject(project, TopologyDepth.Tree);
            List<DiscoveredDevice> matched = snapshot.Devices.Where(d => ExportSelector.MatchesDevice(d.Info, request)).ToList();
            ExportIndexReport index = CreateIndex(request, project, root, matched.Count);

            if (request.ExportHardware)
            {
                string hardwareFile = Path.Combine(root, "hardware.json");
                WriteJson(hardwareFile, HardwareExporter.BuildHardwareExportObject(project, snapshot, matched, result.Diagnostics));
                index.HardwareFile = "hardware.json";
                result.Artifacts.Add(hardwareFile);
            }

            if (request.ExportCax)
                CaxScopeExporter.Export(project, snapshot, matched, root, index, result);

            if (request.ExportGraphics)
                GraphicsScopeExporter.Export(project, root, index, result);

            foreach (DiscoveredDevice device in matched)
                index.Devices.Add(ExportDevice(device, request, root, index, result));

            if (request.ExportPlcTags || request.ExportPlcTypes || request.ExportProgramBlocks || request.ExportTechnologyObjects)
                SoftwareUnitWarnings.Add(matched.Select(d => d.Info), result.Diagnostics);

            index.Stats.SkippedCount = index.Skipped.Count;
            if (index.Skipped.Count > 0)
            {
                ExportSkippedItem first = index.Skipped[0];
                result.Diagnostics.AddWarning(
                    "EXPORT_ITEMS_SKIPPED",
                    TextFormat.Format(OpennessText.Export_ItemsSkipped,
                        index.Skipped.Count, first.Device, first.Scope, first.Item, first.Reason));
            }

            string indexFile = Path.Combine(root, "index.json");
            WriteJson(indexFile, index);
            result.Artifacts.Insert(0, indexFile);
            result.Data["index"] = index;
        }

        private static ExportIndexReport CreateIndex(ExportRequest request, Project project, string root, int matchedDevices)
        {
            var index = new ExportIndexReport
            {
                ProjectName = project.Name,
                ProjectPath = Path.GetFullPath(request.ProjectPath),
                OutputDirectory = root,
                Format = request.Format,
                Scopes = ExportSelector.GetActiveScopeNames(request),
                Filters = new Dictionary<string, object>
                {
                    ["devices"] = request.DevicePatterns,
                    ["groups"] = request.GroupPatterns,
                    ["roles"] = request.Roles,
                    ["blockGroups"] = request.BlockGroupPatterns,
                    ["blocks"] = request.BlockPatterns,
                    ["includeSystemBlocks"] = request.IncludeSystemBlocks,
                    ["compileBeforeExport"] = request.CompileBeforeExport
                }
            };
            index.Stats.MatchedDevices = matchedDevices;
            return index;
        }

        private static ExportedDeviceSummary ExportDevice(
            DiscoveredDevice device, ExportRequest request, string root, ExportIndexReport index, ToolResult result)
        {
            bool needRaw = request.Format == ExportFormat.Raw || request.Format == ExportFormat.Both;
            bool needAi = request.Format == ExportFormat.Ai || request.Format == ExportFormat.Both;
            var entry = new ExportedDeviceSummary
            {
                Name = device.Info.Name,
                Group = device.Info.Group,
                Role = device.Info.Role,
                Ip = device.Info.Ip
            };

            if (device.PlcSoftware != null)
            {
                if (request.CompileBeforeExport) CompileInMemory(device, entry, result);
                ExportPlc(device, request, root, needRaw, needAi, entry, index, result);
            }
            else if (device.HmiSoftware != null)
            {
                HmiAndDriveExporters.ExportHmiDevice(device, request, root, needRaw, needAi, entry, index, result);
            }
            else if (device.Info.Role == "VFD" || device.DriveContainers.Count > 0)
            {
                HmiAndDriveExporters.ExportVfdDevice(device, request, root, entry, index, result);
            }
            return entry;
        }

        private static void ExportPlc(
            DiscoveredDevice device, ExportRequest request, string root, bool needRaw, bool needAi,
            ExportedDeviceSummary entry, ExportIndexReport index, ToolResult result)
        {
            string safeName = SanitizeSegment(device.Info.Name);
            string relative = $"plc/{safeName}";
            string directory = Path.Combine(root, "plc", safeName);

            if (request.ExportPlcTags)
                PlcTagExporter.ExportPlcTags(device, directory, relative, needRaw, entry, index, result);
            if (request.ExportPlcTypes)
                PlcTypeExporter.ExportPlcTypes(device, directory, relative, needRaw, needAi, entry, index, result);
            if (request.ExportProgramBlocks)
                PlcBlockExporter.ExportProgramBlocks(device, request, directory, relative, needRaw, needAi, entry, index, result);
            if (request.ExportTechnologyObjects)
                TechnologyObjectExporter.ExportTechnologyObjects(device, directory, relative, needRaw, needAi, entry, index, result);
        }

        /// <summary>Inconsistent blocks cannot be exported. The compilation stays in memory: the project is not saved.</summary>
        private static void CompileInMemory(DiscoveredDevice device, ExportedDeviceSummary entry, ToolResult result)
        {
            try
            {
                CompilerSummary compiled = ProjectCompiler.Compile(device.PlcSoftware) ?? ProjectCompiler.Compile(device.Device);
                entry.PreExportCompile = compiled;
                result.Compiler = CompilerSummaryMerger.Merge(result.Compiler, compiled);
            }
            catch (Exception ex)
            {
                entry.Notes.Add($"Pre-export compile warning on '{device.Info.Name}': {ex.Message}");
            }
        }
    }
}
