using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Diff;
using TiaGen.Core.Export;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Runtime;

namespace TiaGen.Cli
{
    /// <summary>Prints a command result for people, or as JSON for scripts.</summary>
    internal static class ConsoleReport
    {
        private const int MaxCompilerErrors = 10;

        public static void Print(ToolResult result, bool asJson)
        {
            if (asJson)
            {
                // [INTENT AND RATIONALE] A program that reads the JSON may expect UTF-8 or the console code page.
                // ASCII is the same in both, so names and messages arrive intact.
                Console.WriteLine(result.ToJson(indented: true, asciiOnly: Console.IsOutputRedirected));
                return;
            }

            Console.WriteLine($"[{result.Command}] {(result.Ok ? CliText.Status_Ok : CliText.Status_Failed)} ({result.DurationMs} ms)");

            if (result.Data.TryGetValue("report", out object docObj) && docObj is DoctorReport doc)
            {
                PrintDoctor(doc);
            }
            else if (result.Ok && result.Data.TryGetValue("topology", out object topoObj) && topoObj is ProjectTopologyReport topo)
            {
                PrintTopology(topo);
            }
            else if (result.Data.TryGetValue("diff", out object diffObj) && diffObj is ExportDiffReport diff)
            {
                Console.Write(ExportDiffEngine.RenderConsole(diff));
            }
            else if (result.Ok && result.Data.TryGetValue("index", out object idxObj) && idxObj is ExportIndexReport idx)
            {
                PrintExport(idx);
            }
            else if (result.Data.TryGetValue("actions", out object actObj) && actObj is IEnumerable<string> actions)
            {
                foreach (string a in actions)
                    Console.WriteLine($"  - {a}");
            }

            foreach (var d in result.Diagnostics)
            {
                Console.WriteLine($"  [{Name(d.Severity)}] {d.Code}: {d.Message}");
                foreach (var det in d.Details)
                    Console.WriteLine($"      -> {det}");
            }
            if (result.Compiler != null)
            {
                Line(2, CliText.Report_Compiler, result.Compiler.State, result.Compiler.ErrorCount, result.Compiler.WarningCount);
                foreach (CompilerMessageItem message in result.Compiler.FindErrorMessages().Take(MaxCompilerErrors))
                    Console.WriteLine($"    [{CliText.Severity_Error}] {message.Path}: {message.Description}");
            }
            foreach (var art in result.Artifacts)
                Line(2, CliText.Report_Artifact, art);
        }

        private static void PrintDoctor(DoctorReport doc)
        {
            string installed = doc.InstalledSupportedVersions.Count > 0
                ? string.Join(", ", doc.InstalledSupportedVersions.Select(v => "V" + v))
                : CliText.Doctor_NoneInstalled;
            string publicApi = doc.ResolvedPublicApiDirectory ?? CliText.Doctor_PublicApiNotFound;

            Line(2, CliText.Doctor_Versions, doc.TargetMajorVersion, doc.CompiledApiMajorVersion, installed);
            Line(2, CliText.Doctor_System, doc.WindowsVersion, doc.DotNetFrameworkVersion);
            if (doc.UsingLtsCompatibilityBinding)
                Line(2, CliText.Doctor_PublicApiCompatibility, publicApi, doc.CompiledApiMajorVersion);
            else
                Line(2, CliText.Doctor_PublicApi, publicApi);
            Line(2, CliText.Doctor_Whitelist,
                doc.Whitelist?.IsValid == true ? CliText.Doctor_WhitelistValid : CliText.Doctor_WhitelistMissing,
                doc.IsInOpennessUserGroup ? CliText.Doctor_Yes : CliText.Doctor_No);
            foreach (string w in doc.Warnings)
                Console.WriteLine($"  [{CliText.Severity_Warning}] {w}");
        }

        private static void PrintExport(ExportIndexReport idx)
        {
            ExportStats stats = idx.Stats;
            Line(2, CliText.Export_Project, idx.ProjectName, idx.Format, string.Join(", ", idx.Scopes));
            Line(2, CliText.Export_Stats,
                stats.MatchedDevices, stats.ExportedTagTables, stats.ExportedTags, stats.ExportedTypes, stats.ExportedBlocks,
                stats.ExportedTechnologyObjects, stats.ExportedHmiTagTables, stats.ExportedHmiTags, stats.ExportedHmiScreens,
                stats.ExportedHmiConnections, stats.ExportedHmiScripts, stats.ExportedDriveObjects,
                stats.ExportedDriveParameters, stats.SkippedCount);
        }

        private static void PrintTopology(ProjectTopologyReport topo)
        {
            Line(2, CliText.Topology_Project, topo.ProjectName, topo.Depth);
            if (topo.Subnets.Count > 0)
            {
                Line(2, CliText.Topology_Subnets);
                foreach (var s in topo.Subnets)
                    Console.WriteLine($"    - {s.Name} ({s.Type})");
            }
            if (topo.IoSystems.Count > 0)
            {
                Line(2, CliText.Topology_IoSystems);
                foreach (var io in topo.IoSystems)
                    Console.WriteLine("    - " + TextFormat.Format(
                        CliText.Topology_IoSystem, io.Name, io.ControllerDevice ?? "?", string.Join(", ", io.IoDevices)));
            }
            Line(2, CliText.Topology_Devices, topo.Devices.Count);
            foreach (var d in topo.Devices)
            {
                string grp = string.IsNullOrEmpty(d.Group) ? "" : " " + TextFormat.Format(CliText.Topology_DeviceGroup, d.Group);
                string ip = string.IsNullOrEmpty(d.Ip) ? "" : $" IP={d.Ip}";
                string ctrl = string.IsNullOrEmpty(d.IoController) ? "" : " " + TextFormat.Format(CliText.Topology_IoController, d.IoController);
                Console.WriteLine($"    - [{d.Role}] {d.Name}{grp}{ip}{ctrl}");
                if (d.Plc != null)
                {
                    Line(8, CliText.Topology_Plc, d.Plc.TotalBlocks, d.Plc.TotalTypes, d.Plc.TotalTagTables, d.Plc.TotalTags,
                        d.Plc.TechnologyObjectsCount);
                    foreach (var bg in d.Plc.BlockGroups)
                        Line(10, CliText.Topology_BlockGroup, bg.Path, bg.Count);
                }
                else if (d.Hmi != null)
                {
                    Line(8, d.Hmi.AlarmsCount.HasValue ? CliText.Topology_HmiWithAlarms : CliText.Topology_Hmi, d.Hmi.RuntimeType,
                        Count(d.Hmi.ScreensCount), Count(d.Hmi.TemplatesCount), Count(d.Hmi.PopupsCount), Count(d.Hmi.TagTablesCount),
                        Count(d.Hmi.ConnectionsCount), Count(d.Hmi.ScriptsCount), Count(d.Hmi.TextListsCount), Count(d.Hmi.AlarmsCount));
                }
                else if (d.Vfd != null)
                {
                    Line(8, CliText.Topology_Drive, d.Vfd.DriveObjectsCount, d.Vfd.TelegramsCount);
                    foreach (var tg in d.Vfd.Telegrams)
                        Line(10, CliText.Topology_Telegram, tg);
                }
            }
        }

        private static void Line(int indent, string text, params object[] values) =>
            Console.WriteLine(new string(' ', indent) + TextFormat.Format(text, values));

        // Null means that TIA Portal did not offer this list, which is not the same as an empty one.
        private static object Count(int? value) => value.HasValue ? (object)value.Value : "?";

        private static string Name(DiagnosticSeverity severity)
        {
            switch (severity)
            {
                case DiagnosticSeverity.Error: return CliText.Severity_Error;
                case DiagnosticSeverity.Warning: return CliText.Severity_Warning;
                default: return CliText.Severity_Info;
            }
        }
    }
}
