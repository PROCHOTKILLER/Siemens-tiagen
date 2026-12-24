using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Apply;
using TiaGen.Core.Diff;
using TiaGen.Core.Export;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Mcp;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Schema;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Export;
using TiaGen.Openness.Inspection;
using TiaGen.Openness.Runtime;

namespace TiaGen.Cli
{
    /// <summary>
    /// Wires McpServer over stdio while isolating Console.Out so JSON-RPC frames remain uncorrupted.
    /// </summary>
    internal static class McpHost
    {
        public static int Run(int defaultTiaVersion)
        {
            TextWriter protocolOut = Console.Out;
            TextReader protocolIn = Console.In;

            Console.SetOut(Console.Error);

            try
            {
                var server = new McpServer((toolName, args) => DispatchTool(toolName, args, defaultTiaVersion));
                server.RunStdioLoop(protocolIn, protocolOut);
                return 0;
            }
            finally
            {
                Console.SetOut(protocolOut);
            }
        }

        private static ToolResult DispatchTool(string toolName, JObject args, int defaultTiaVersion)
        {
            var sw = Stopwatch.StartNew();
            ToolResult result;

            switch ((toolName ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "tiagen_doctor":
                {
                    int ver = args.Value<int?>("tiaVersion") ?? defaultTiaVersion;
                    string exePath = Assembly.GetEntryAssembly().Location;
                    DoctorReport report = EnvironmentDoctor.Run(exePath, ver);
                    result = new ToolResult { Command = "doctor", Ok = report.Ready, ExitCode = report.Ready ? 0 : 1 };
                    result.Data["report"] = report;
                    break;
                }

                case "tiagen_capabilities":
                {
                    result = new ToolResult
                    {
                        Command = "capabilities",
                        Ok = true,
                        ExitCode = 0,
                        Data = CapabilitiesProvider.GetCapabilities()
                    };
                    break;
                }

                case "tiagen_plan":
                {
                    string manifestPath = args.Value<string>("manifestPath")
                        ?? throw new ArgumentException("manifestPath is required.");
                    var manifest = ManifestLoader.LoadFromFile(manifestPath, out string manifestDir);
                    var outcome = new ProjectPlanner().CreatePlan(manifest, manifestDir);
                    result = new ToolResult
                    {
                        Command = "plan",
                        Ok = !outcome.HasErrors,
                        ExitCode = outcome.HasErrors ? 1 : 0,
                        Diagnostics = outcome.Diagnostics
                    };
                    result.Data["plan"] = outcome.Plan;
                    break;
                }

                case "tiagen_compile_lad":
                {
                    string ladPath = Path.GetFullPath(args.Value<string>("ladPath")
                        ?? throw new ArgumentException("ladPath is required."));
                    int ver = args.Value<int?>("tiaVersion") ?? defaultTiaVersion;
                    LadBlockSpec spec = LadValidator.LoadFromFile(ladPath);
                    var issues = LadValidator.Validate(spec, ladPath);
                    result = new ToolResult
                    {
                        Command = "compile-lad",
                        Diagnostics = issues,
                        Ok = issues.Count == 0,
                        ExitCode = issues.Count == 0 ? 0 : 1
                    };
                    if (result.Ok)
                    {
                        string xml = LadXmlGenerator.GenerateXml(spec, ver);
                        string outArg = args.Value<string>("outputPath");
                        string outFile = !string.IsNullOrWhiteSpace(outArg)
                            ? Path.GetFullPath(outArg)
                            : Path.Combine(Path.GetDirectoryName(ladPath) ?? Environment.CurrentDirectory, spec.Name + ".xml");
                        string outDir = Path.GetDirectoryName(outFile);
                        if (!string.IsNullOrWhiteSpace(outDir)) Directory.CreateDirectory(outDir);
                        File.WriteAllText(outFile, xml, new UTF8Encoding(false));
                        result.Artifacts.Add(outFile);
                        DiagnosticIssue timingNotice = CyclicInterruptTiming.CheckXmlOnly(spec);
                        if (timingNotice != null) result.Diagnostics.Add(timingNotice);
                        result.Data["outputXml"] = outFile;
                        result.Data["blockName"] = spec.Name;
                        result.Data["networkCount"] = spec.Networks.Count;
                    }
                    break;
                }

                case "tiagen_diff":
                {
                    string baseDir = args.Value<string>("baseDir") ?? throw new ArgumentException("baseDir is required.");
                    string targetDir = args.Value<string>("targetDir") ?? throw new ArgumentException("targetDir is required.");
                    ExportDiffReport report = ExportDiffEngine.CompareDirectories(baseDir, targetDir);
                    result = new ToolResult { Command = "diff", Ok = true, ExitCode = 0 };
                    result.Data["diff"] = report;

                    string mdPath = args.Value<string>("markdownOutputPath");
                    if (!string.IsNullOrWhiteSpace(mdPath))
                    {
                        string absMd = Path.GetFullPath(mdPath);
                        string dir = Path.GetDirectoryName(absMd);
                        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                        File.WriteAllText(absMd, ExportDiffEngine.RenderMarkdown(report), new UTF8Encoding(false));
                        result.Artifacts.Add(absMd);
                    }
                    break;
                }

                case "tiagen_topology":
                {
                    string projectPath = args.Value<string>("projectPath") ?? throw new ArgumentException("projectPath is required.");
                    string depthRaw = args.Value<string>("depth") ?? "summary";
                    if (!Enum.TryParse(depthRaw, ignoreCase: true, out TopologyDepth depth))
                        throw new ArgumentException($"Invalid depth '{depthRaw}'. Allowed: summary, tree.");
                    bool attach = args.Value<bool?>("attach") ?? false;
                    result = new ProjectTopologyService().GetTopology(projectPath, depth, attach);
                    break;
                }

                case "tiagen_export":
                {
                    string projectPath = args.Value<string>("projectPath") ?? throw new ArgumentException("projectPath is required.");
                    string outputDir = args.Value<string>("outputDir") ?? throw new ArgumentException("outputDir is required.");
                    string formatRaw = args.Value<string>("format") ?? "ai";
                    if (!Enum.TryParse(formatRaw, ignoreCase: true, out ExportFormat format))
                        throw new ArgumentException($"Invalid format '{formatRaw}'. Allowed: raw, ai, both.");

                    var scopes = new HashSet<string>(ReadStringList(args, "scopes"), StringComparer.OrdinalIgnoreCase);
                    bool allScopes = scopes.Count == 0 || scopes.Contains("all");
                    bool hmiAll = scopes.Contains("hmi-all");

                    var req = new ExportRequest
                    {
                        ProjectPath = projectPath,
                        OutputDirectory = outputDir,
                        Format = format,
                        AttachRunning = args.Value<bool?>("attach") ?? false,
                        DevicePatterns = ReadStringList(args, "devices"),
                        Roles = ReadStringList(args, "roles"),
                        BlockPatterns = ReadStringList(args, "blocks"),
                        BlockGroupPatterns = ReadStringList(args, "blockGroups"),
                        CompileBeforeExport = args.Value<bool?>("compileBeforeExport") ?? false,
                        AllScopes = allScopes,
                        ExportHardware = scopes.Contains("hardware"),
                        ExportPlcTags = scopes.Contains("plc-tags"),
                        ExportPlcTypes = scopes.Contains("plc-types"),
                        ExportProgramBlocks = scopes.Contains("program-blocks"),
                        ExportTechnologyObjects = scopes.Contains("technology-objects"),
                        ExportHmiTags = hmiAll || scopes.Contains("hmi-tags"),
                        ExportHmiConnections = hmiAll || scopes.Contains("hmi-connections"),
                        ExportHmiScreens = hmiAll || scopes.Contains("hmi-screens"),
                        ExportHmiScripts = hmiAll || scopes.Contains("hmi-scripts"),
                        ExportHmiTextLists = hmiAll || scopes.Contains("hmi-textlists"),
                        ExportHmiAlarms = hmiAll || scopes.Contains("hmi-alarms"),
                        ExportDriveParams = scopes.Contains("drive-params"),
                        ExportCax = scopes.Contains("cax")
                    };

                    result = new ProjectExporter().Export(req);
                    break;
                }

                case "tiagen_build":
                {
                    string manifestPath = args.Value<string>("manifestPath") ?? throw new ArgumentException("manifestPath is required.");
                    var manifest = ManifestLoader.LoadFromFile(manifestPath, out string manifestDir);
                    var outcome = new ProjectPlanner().CreatePlan(manifest, manifestDir);
                    if (outcome.HasErrors)
                    {
                        result = new ToolResult { Command = "build", Ok = false, ExitCode = 1, Diagnostics = outcome.Diagnostics };
                    }
                    else
                    {
                        bool ui = args.Value<bool?>("ui") ?? false;
                        bool attach = args.Value<bool?>("attach") ?? false;
                        result = new BuildOrchestrator().ExecuteBuild(outcome.Plan, ui, attach);
                    }
                    break;
                }

                case "tiagen_apply":
                {
                    string projectPath = args.Value<string>("projectPath") ?? throw new ArgumentException("projectPath is required.");
                    var req = new ApplyRequest
                    {
                        ProjectPath = projectPath,
                        DeviceName = args.Value<string>("device"),
                        PatchFile = args.Value<string>("patchFile"),
                        SourceFiles = ReadStringList(args, "files"),
                        TargetGroup = args.Value<string>("targetGroup"),
                        CliTags = ReadStringList(args, "tags"),
                        CliStartValues = ReadStringList(args, "startValues"),
                        DeleteBlocks = ReadStringList(args, "deleteBlocks"),
                        DryRun = args.Value<bool?>("dryRun") ?? false,
                        BackupEnabled = args.Value<bool?>("backup") ?? true,
                        Compile = args.Value<bool?>("compile") ?? true,
                        Save = args.Value<bool?>("save") ?? true,
                        AllowProtected = args.Value<bool?>("allowProtected") ?? false,
                        AllowSafety = args.Value<bool?>("allowSafety") ?? false,
                        TimeoutSeconds = args.Value<int?>("timeoutSeconds"),
                        AttachRunning = args.Value<bool?>("attach") ?? false,
                        TiaMajorVersion = ApplyPatchPlanner.InferTiaMajorVersionFromPath(projectPath, defaultTiaVersion)
                    };

                    ApplyPlanOutcome planOutcome = ApplyPatchPlanner.BuildPlan(req);
                    if (planOutcome.HasErrors)
                    {
                        result = new ToolResult { Command = "apply", Ok = false, ExitCode = 1, Diagnostics = planOutcome.Diagnostics };
                    }
                    else if (req.DryRun)
                    {
                        result = new ToolResult { Command = "apply", Ok = true, ExitCode = 0 };
                        result.Data["dryRun"] = true;
                        result.Data["plan"] = planOutcome.Plan;
                    }
                    else
                    {
                        result = new ApplyOrchestrator().ExecuteApply(req, planOutcome.Plan);
                    }
                    break;
                }

                case "tiagen_verify":
                {
                    string projectPath = args.Value<string>("projectPath") ?? throw new ArgumentException("projectPath is required.");
                    bool attach = args.Value<bool?>("attach") ?? false;
                    result = new ProjectInspector().Verify(projectPath, attach);
                    break;
                }

                default:
                    return null;
            }

            sw.Stop();
            if (result != null) result.DurationMs = sw.ElapsedMilliseconds;
            return result;
        }

        private static List<string> ReadStringList(JObject obj, string key)
        {
            var list = new List<string>();
            if (obj?[key] is JArray arr)
            {
                foreach (var item in arr)
                {
                    string s = item?.ToString();
                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
                }
            }
            return list;
        }
    }
}
