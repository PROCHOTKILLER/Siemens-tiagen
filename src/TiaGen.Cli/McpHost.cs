using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Apply;
using TiaGen.Core.Export;
using TiaGen.Core.Mcp;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Export;
using TiaGen.Openness.Inspection;

namespace TiaGen.Cli
{
    /// <summary>
    /// Runs the MCP server on standard input and output.
    /// </summary>
    /// <remarks>
    /// Anything else that writes to the console goes to standard error, because one extra line
    /// would corrupt the protocol. <see cref="McpServer"/> has already checked names and types of the arguments.
    /// </remarks>
    internal static class McpHost
    {
        public static int Run(int defaultTiaVersion, McpPermissions permissions)
        {
            TextWriter originalOutput = Console.Out;
            Console.SetOut(Console.Error);
            try
            {
                var server = new McpServer((tool, args) => Dispatch(tool, args, defaultTiaVersion), permissions);
                using (Stream input = Console.OpenStandardInput())
                using (Stream output = Console.OpenStandardOutput())
                    server.RunStdioLoop(input, output);
                return 0;
            }
            finally
            {
                Console.SetOut(originalOutput);
            }
        }

        private static ToolResult Dispatch(string tool, JObject args, int defaultTiaVersion)
        {
            var watch = Stopwatch.StartNew();
            ToolResult result = Execute(tool, args, defaultTiaVersion);
            result.DurationMs = watch.ElapsedMilliseconds;
            return result;
        }

        private static ToolResult Execute(string tool, JObject args, int defaultTiaVersion)
        {
            int tiaVersion = args.Value<int?>("tiaVersion") ?? defaultTiaVersion;
            bool attach = Flag(args, "attach");
            switch (tool)
            {
                case "tiagen_doctor":
                    return ToolCommands.Doctor(tiaVersion);
                case "tiagen_capabilities":
                    return ToolCommands.Capabilities();
                case "tiagen_plan":
                    return ToolCommands.Plan(Text(args, "manifestPath"));
                case "tiagen_compile_lad":
                    return ToolCommands.CompileLad(Text(args, "ladPath"), Text(args, "outputPath"), tiaVersion);
                case "tiagen_diff":
                    return ToolCommands.Diff(Text(args, "baseDir"), Text(args, "targetDir"), Text(args, "markdownOutputPath"), exitCodeOnDiff: false);
                case "tiagen_topology":
                    return new ProjectTopologyService().GetTopology(
                        Text(args, "projectPath"), Choice(args, "depth", TopologyDepth.Summary), attach);
                case "tiagen_export":
                    return new ProjectExporter().Export(ReadExportRequest(args));
                case "tiagen_build":
                    return ToolCommands.Build(Text(args, "manifestPath"), Flag(args, "ui"), attach, backup: true);
                case "tiagen_apply":
                    return ToolCommands.Apply(ReadApplyRequest(args, defaultTiaVersion));
                case "tiagen_verify":
                    return new ProjectInspector().Verify(Text(args, "projectPath"), attach);
                default:
                    throw new InvalidOperationException($"Tool '{tool}' is in the catalog but has no handler.");
            }
        }

        private static ExportRequest ReadExportRequest(JObject args)
        {
            var request = new ExportRequest
            {
                ProjectPath = Text(args, "projectPath"),
                OutputDirectory = Text(args, "outputDir"),
                Format = Choice(args, "format", ExportFormat.Ai),
                AttachRunning = Flag(args, "attach"),
                DevicePatterns = Texts(args, "devices"),
                Roles = Texts(args, "roles"),
                BlockPatterns = Texts(args, "blocks"),
                BlockGroupPatterns = Texts(args, "blockGroups"),
                CompileBeforeExport = Flag(args, "compileBeforeExport")
            };
            List<string> scopes = Texts(args, "scopes");
            ExportScopes.Enable(request, scopes.Count == 0 ? new List<string> { ExportScopes.All } : scopes);
            return request;
        }

        private static ApplyRequest ReadApplyRequest(JObject args, int defaultTiaVersion)
        {
            string projectPath = Text(args, "projectPath");
            return new ApplyRequest
            {
                ProjectPath = projectPath,
                DeviceName = Text(args, "device"),
                PatchFile = Text(args, "patchFile"),
                SourceFiles = Texts(args, "files"),
                TargetGroup = Text(args, "targetGroup"),
                CliTags = Texts(args, "tags"),
                CliStartValues = Texts(args, "startValues"),
                DeleteBlocks = Texts(args, "deleteBlocks"),
                DryRun = Flag(args, "dryRun"),
                BackupEnabled = Flag(args, "backup", defaultValue: true),
                Compile = Flag(args, "compile", defaultValue: true),
                Save = Flag(args, "save", defaultValue: true),
                AllowProtected = Flag(args, "allowProtected"),
                AllowSafety = Flag(args, "allowSafety"),
                TimeoutSeconds = args.Value<int?>("timeoutSeconds"),
                AttachRunning = Flag(args, "attach"),
                TiaMajorVersion = ApplyPatchPlanner.InferTiaMajorVersionFromPath(projectPath, defaultTiaVersion)
            };
        }

        private static string Text(JObject args, string name) => args.Value<string>(name);

        private static bool Flag(JObject args, string name, bool defaultValue = false) => args.Value<bool?>(name) ?? defaultValue;

        private static T Choice<T>(JObject args, string name, T defaultValue) where T : struct
        {
            string text = Text(args, name);
            return text == null ? defaultValue : (T)Enum.Parse(typeof(T), text, ignoreCase: true);
        }

        private static List<string> Texts(JObject args, string name) =>
            (args[name] as JArray)?.Select(item => (string)item).Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
            ?? new List<string>();
    }
}
