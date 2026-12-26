using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Diff;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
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
                Console.WriteLine(result.ToJson(indented: true));
                return;
            }

            Console.WriteLine($"[{result.Command}] {(result.Ok ? "OK" : "FAILED")} ({result.DurationMs} ms)");

            if (result.Data.TryGetValue("report", out object docObj) && docObj is DoctorReport doc)
            {
                string bindingNote = doc.UsingLtsCompatibilityBinding
                    ? $" (LTS V{doc.CompiledApiMajorVersion} API compatibility mode)"
                    : string.Empty;
                Console.WriteLine($"  Target TIA: V{doc.TargetMajorVersion} | Compiled API: V{doc.CompiledApiMajorVersion} | Installed V17-V20: {(doc.InstalledSupportedVersions.Count > 0 ? string.Join(", ", doc.InstalledSupportedVersions.Select(v => "V" + v)) : "none")}");
                Console.WriteLine($"  System    : {doc.WindowsVersion} | .NET Framework: {doc.DotNetFrameworkVersion}");
                Console.WriteLine($"  PublicAPI : {doc.ResolvedPublicApiDirectory ?? "(not found)"}{bindingNote}");
                Console.WriteLine($"  Whitelist : {(doc.Whitelist?.IsValid == true ? "Valid" : "Missing/Stale")} | Openness Group: {(doc.IsInOpennessUserGroup ? "Yes" : "No")}");
                foreach (string w in doc.Warnings)
                    Console.WriteLine($"  [Warning] {w}");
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
                Console.WriteLine($"  Project: {idx.ProjectName} | Format: {idx.Format} | Scopes: {string.Join(", ", idx.Scopes)}");
                Console.WriteLine($"  Matched devices: {idx.Stats.MatchedDevices} | PLC: {idx.Stats.ExportedTagTables} tagTables ({idx.Stats.ExportedTags} tags), {idx.Stats.ExportedTypes} UDTs, {idx.Stats.ExportedBlocks} blocks, {idx.Stats.ExportedTechnologyObjects} TOs | HMI: {idx.Stats.ExportedHmiTagTables} tagTables ({idx.Stats.ExportedHmiTags} tags), {idx.Stats.ExportedHmiScreens} screens, {idx.Stats.ExportedHmiConnections} conns, {idx.Stats.ExportedHmiScripts} scripts | VFD: {idx.Stats.ExportedDriveObjects} DOs ({idx.Stats.ExportedDriveParameters} params) | Skipped: {idx.Stats.SkippedCount}");
            }
            else if (result.Data.TryGetValue("actions", out object actObj) && actObj is IEnumerable<string> actions)
            {
                foreach (string a in actions)
                    Console.WriteLine($"  - {a}");
            }

            foreach (var d in result.Diagnostics)
            {
                Console.WriteLine($"  [{d.Severity}] {d.Code}: {d.Message}");
                foreach (var det in d.Details)
                    Console.WriteLine($"      -> {det}");
            }
            if (result.Compiler != null)
            {
                Console.WriteLine($"  Compiler: {result.Compiler.State} (Errors: {result.Compiler.ErrorCount}, Warnings: {result.Compiler.WarningCount})");
                foreach (CompilerMessageItem message in result.Compiler.FindErrorMessages().Take(MaxCompilerErrors))
                    Console.WriteLine($"    [Error] {message.Path}: {message.Description}");
            }
            foreach (var art in result.Artifacts)
                Console.WriteLine($"  Artifact: {art}");
        }

        private static void PrintTopology(ProjectTopologyReport topo)
        {
            Console.WriteLine($"  Project: {topo.ProjectName} (Depth: {topo.Depth})");
            if (topo.Subnets.Count > 0)
            {
                Console.WriteLine("  Subnets:");
                foreach (var s in topo.Subnets)
                    Console.WriteLine($"    - {s.Name} ({s.Type})");
            }
            if (topo.IoSystems.Count > 0)
            {
                Console.WriteLine("  PROFINET IO-Systems:");
                foreach (var io in topo.IoSystems)
                    Console.WriteLine($"    - {io.Name} [Controller: {io.ControllerDevice ?? "?"}] -> IO-Devices: {string.Join(", ", io.IoDevices)}");
            }
            Console.WriteLine($"  Devices ({topo.Devices.Count}):");
            foreach (var d in topo.Devices)
            {
                string grp = string.IsNullOrEmpty(d.Group) ? "" : $" [Group: {d.Group}]";
                string ip = string.IsNullOrEmpty(d.Ip) ? "" : $" IP={d.Ip}";
                string ctrl = string.IsNullOrEmpty(d.IoController) ? "" : $" IO-Controller={d.IoController}";
                Console.WriteLine($"    - [{d.Role}] {d.Name}{grp}{ip}{ctrl}");
                if (d.Plc != null)
                {
                    Console.WriteLine($"        PLC: {d.Plc.TotalBlocks} blocks, {d.Plc.TotalTypes} UDTs, {d.Plc.TotalTagTables} tag tables ({d.Plc.TotalTags} tags), {d.Plc.TechnologyObjectsCount} TOs");
                    foreach (var bg in d.Plc.BlockGroups)
                        Console.WriteLine($"          BlockGroup: {bg.Path} ({bg.Count})");
                }
                else if (d.Hmi != null)
                {
                    Console.WriteLine($"        HMI ({d.Hmi.RuntimeType}): screens={d.Hmi.ScreensCount?.ToString() ?? "?"}, templates={d.Hmi.TemplatesCount?.ToString() ?? "?"}, popups={d.Hmi.PopupsCount?.ToString() ?? "?"}, tagTables={d.Hmi.TagTablesCount?.ToString() ?? "?"}, connections={d.Hmi.ConnectionsCount?.ToString() ?? "?"}, scripts={d.Hmi.ScriptsCount?.ToString() ?? "?"}, textLists={d.Hmi.TextListsCount?.ToString() ?? "?"}" + (d.Hmi.AlarmsCount.HasValue ? $", alarms={d.Hmi.AlarmsCount}" : ""));
                }
                else if (d.Vfd != null)
                {
                    Console.WriteLine($"        VFD: {d.Vfd.DriveObjectsCount} drive objects, {d.Vfd.TelegramsCount} telegrams");
                    foreach (var tg in d.Vfd.Telegrams)
                        Console.WriteLine($"          Telegram: {tg}");
                }
            }
        }
    }
}
