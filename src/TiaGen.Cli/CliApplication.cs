using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using TiaGen.Core.Apply;
using TiaGen.Core.Diff;
using TiaGen.Core.Export;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Schema;
using TiaGen.Openness.Cax;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Export;
using TiaGen.Openness.Inspection;
using TiaGen.Openness.Runtime;

namespace TiaGen.Cli
{
    internal static class CliApplication
    {
        public static int Run(string[] args, int tiaMajorVersion)
        {
            if (args.Length == 0 || HasFlag(args, "-h") || HasFlag(args, "--help"))
            {
                PrintHelp();
                return 0;
            }

            if (args.Length == 1 && (string.Equals(args[0], "--version", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(args[0], "-v", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(args[0], "version", StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine($"tiagen {GetToolVersion()}");
                return 0;
            }

            if (string.Equals(args[0], "mcp", StringComparison.OrdinalIgnoreCase))
            {
                return McpHost.Run(tiaMajorVersion);
            }

            bool asJson = HasFlag(args, "--json");
            var sw = Stopwatch.StartNew();
            string cmd = args[0].ToLowerInvariant();
            ToolResult result;

            try
            {
                switch (cmd)
                {
                    case "doctor":
                        result = HandleDoctor(args, tiaMajorVersion);
                        break;
                    case "setup":
                        result = HandleSetup(args, tiaMajorVersion);
                        break;
                    case "capabilities":
                        result = new ToolResult
                        {
                            Command = "capabilities",
                            Ok = true,
                            ExitCode = 0,
                            Data = CapabilitiesProvider.GetCapabilities()
                        };
                        break;
                    case "schema":
                        return HandleSchema(args);
                    case "plan":
                        result = HandlePlan(args);
                        break;
                    case "build":
                        result = HandleBuild(args);
                        break;
                    case "apply":
                        result = HandleApply(args, tiaMajorVersion);
                        break;
                    case "diff":
                        result = HandleDiff(args);
                        break;
                    case "verify":
                        result = HandleVerify(args);
                        break;
                    case "inspect":
                        result = HandleInspect(args);
                        break;
                    case "inspect-library":
                        result = HandleInspectLibrary(args);
                        break;
                    case "topology":
                        result = HandleTopology(args);
                        break;
                    case "export":
                        result = HandleExport(args);
                        break;
                    case "cax":
                        result = HandleCax(args);
                        break;
                    case "compile-lad":
                        result = HandleCompileLad(args, tiaMajorVersion);
                        break;
                    case "export-blocks":
                        result = HandleExportBlocks(args);
                        break;
                    default:
                        result = new ToolResult
                        {
                            Command = cmd,
                            Ok = false,
                            ExitCode = 1
                        };
                        result.Diagnostics.Add(new DiagnosticIssue
                        {
                            Code = "CLI_UNKNOWN_CMD",
                            Severity = DiagnosticSeverity.Error,
                            Message = $"Unknown command '{cmd}'. Run 'tiagen --help'."
                        });
                        break;
                }
            }
            catch (Exception ex)
            {
                result = new ToolResult { Command = cmd, Ok = false, ExitCode = 1 };
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "CLI_UNHANDLED",
                    Severity = DiagnosticSeverity.Error,
                    Message = ex.Message
                });
            }

            sw.Stop();
            result.DurationMs = sw.ElapsedMilliseconds;
            EmitResult(result, asJson);
            return result.ExitCode;
        }


        private static int HandleSchema(string[] args)
        {
            string kind = GetOption(args, "--kind") ?? GetPositionalArg(args, 1) ?? "manifest";
            string outPath = GetOption(args, "-o") ?? GetOption(args, "--out");

            if (string.Equals(kind, "all", StringComparison.OrdinalIgnoreCase))
            {
                string outDir = Path.GetFullPath(string.IsNullOrWhiteSpace(outPath) ? "schemas" : outPath);
                Directory.CreateDirectory(outDir);
                foreach (string k in SchemaLibrary.SupportedKinds)
                {
                    string file = Path.Combine(outDir, SchemaLibrary.GetDefaultFileName(k));
                    File.WriteAllText(file, SchemaLibrary.GetSchemaJson(k), new UTF8Encoding(false));
                }
                Console.WriteLine($"[schema] OK - wrote {SchemaLibrary.SupportedKinds.Count} JSON schemas to {outDir}");
                return 0;
            }

            string json = SchemaLibrary.GetSchemaJson(kind);
            if (!string.IsNullOrWhiteSpace(outPath))
            {
                string absOut = Path.GetFullPath(outPath);
                if (Directory.Exists(absOut) || !absOut.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(absOut);
                    absOut = Path.Combine(absOut, SchemaLibrary.GetDefaultFileName(kind));
                }
                else
                {
                    string dir = Path.GetDirectoryName(absOut);
                    if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                }
                File.WriteAllText(absOut, json, new UTF8Encoding(false));
                Console.WriteLine($"[schema] OK - wrote {absOut}");
                return 0;
            }

            Console.WriteLine(json);
            return 0;
        }

        private static ToolResult HandleDoctor(string[] args, int tiaMajorVersion)
        {
            string exePath = Assembly.GetEntryAssembly().Location;
            string explicitApiDir = GetOption(args, "--tia-api-dir");
            DoctorReport report = EnvironmentDoctor.Run(exePath, tiaMajorVersion, explicitApiDir);
            var res = new ToolResult
            {
                Command = "doctor",
                Ok = report.Ready,
                ExitCode = report.Ready ? 0 : 1
            };
            res.Data["report"] = report;
            return res;
        }

        private static ToolResult HandleSetup(string[] args, int tiaMajorVersion)
        {
            if (args.Length < 2 || !string.Equals(args[1], "whitelist", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Usage: tiagen setup whitelist [--tia 17..20|all]");

            string exePath = Assembly.GetEntryAssembly().Location;
            string tiaArg = GetOption(args, "--tia");

            if (string.Equals(tiaArg, "all", StringComparison.OrdinalIgnoreCase))
            {
                var versions = OpennessRegistryLocator.DetectInstalledSupportedMajorVersions();
                if (versions.Count == 0)
                    throw new InvalidOperationException("No supported TIA Portal installations (V17-V20) were found.");

                var statuses = WhitelistManager.WriteWhitelistEntries(exePath, versions);
                bool allOk = statuses.All(s => s.IsValid);
                var batchRes = new ToolResult
                {
                    Command = "setup whitelist",
                    Ok = allOk,
                    ExitCode = allOk ? 0 : 1
                };
                batchRes.Data["whitelists"] = statuses;
                batchRes.Data["actions"] = statuses.Select(s => $"V{s.TiaMajorVersion}: {(s.IsValid ? "Whitelisted" : "Failed")}").ToList();
                return batchRes;
            }

            WhitelistStatus status = WhitelistManager.WriteWhitelistEntry(exePath, tiaMajorVersion);
            var res = new ToolResult
            {
                Command = "setup whitelist",
                Ok = status.IsValid,
                ExitCode = status.IsValid ? 0 : 1
            };
            res.Data["whitelist"] = status;
            return res;
        }

        private static ToolResult HandlePlan(string[] args)
        {
            string manifestPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen plan <manifest.json> [-o <outDir>] [--json]");

            var manifest = ManifestLoader.LoadFromFile(manifestPath, out string manifestDir);
            var outcome = new ProjectPlanner().CreatePlan(manifest, manifestDir);

            var res = new ToolResult
            {
                Command = "plan",
                Ok = !outcome.HasErrors,
                ExitCode = outcome.HasErrors ? 1 : 0,
                Diagnostics = outcome.Diagnostics
            };

            string outDir = GetOption(args, "-o") ?? GetOption(args, "--out");
            if (!outcome.HasErrors && !string.IsNullOrWhiteSpace(outDir))
            {
                string absOut = Path.GetFullPath(outDir);
                Directory.CreateDirectory(absOut);
                string planFile = Path.Combine(absOut, "plan.json");
                File.WriteAllText(planFile, JsonConvert.SerializeObject(outcome.Plan, Formatting.Indented));
                res.Artifacts.Add(planFile);
            }

            res.Data["plan"] = outcome.Plan;
            return res;
        }

        private static ToolResult HandleBuild(string[] args)
        {
            string manifestPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen build <manifest.json> [--ui] [--attach] [--json]");

            var manifest = ManifestLoader.LoadFromFile(manifestPath, out string manifestDir);
            var outcome = new ProjectPlanner().CreatePlan(manifest, manifestDir);
            if (outcome.HasErrors)
            {
                return new ToolResult
                {
                    Command = "build",
                    Ok = false,
                    ExitCode = 1,
                    Diagnostics = outcome.Diagnostics
                };
            }

            bool forceUi = HasFlag(args, "--ui");
            bool attach = HasFlag(args, "--attach");
            return new BuildOrchestrator().ExecuteBuild(outcome.Plan, forceUi, attach);
        }

        private static ToolResult HandleApply(string[] args, int tiaMajorVersion)
        {
            string projectPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException(
                    "Usage: tiagen apply <project.ap17> [--device <name>] [--patch <patch.json>] [--file <src> ...] [--target-group <grp>] [--set-start-value <DB.Member=Val> ...] [--tag <Table:Name:Type:Addr> ...] [--delete-block <name> ...] [--backup <path.zap17> | --no-backup] [--allow-protected] [--allow-safety] [--no-compile] [--no-save] [--save-on-error] [--ui] [--attach] [--json]");

            var req = new ApplyRequest
            {
                ProjectPath = projectPath,
                DeviceName = GetOption(args, "--device"),
                PatchFile = GetOption(args, "--patch"),
                SourceFiles = GetOptions(args, "--file"),
                TargetGroup = GetOption(args, "--target-group"),
                CliTags = GetOptions(args, "--tag"),
                CliStartValues = GetOptions(args, "--set-start-value"),
                DeleteBlocks = GetOptions(args, "--delete-block"),
                BackupEnabled = !HasFlag(args, "--no-backup"),
                BackupPath = GetOption(args, "--backup"),
                Compile = !HasFlag(args, "--no-compile"),
                Save = !HasFlag(args, "--no-save"),
                SaveOnCompileError = HasFlag(args, "--save-on-error"),
                AllowProtected = HasFlag(args, "--allow-protected"),
                AllowSafety = HasFlag(args, "--allow-safety"),
                DryRun = HasFlag(args, "--dry-run"),
                TimeoutSeconds = int.TryParse(GetOption(args, "--timeout"), out int timeoutSec) ? (int?)timeoutSec : null,
                AttachRunning = HasFlag(args, "--attach"),
                ForceUi = HasFlag(args, "--ui"),
                TiaMajorVersion = ApplyPatchPlanner.InferTiaMajorVersionFromPath(projectPath, tiaMajorVersion)
            };

            ApplyPlanOutcome planOutcome = ApplyPatchPlanner.BuildPlan(req);
            if (planOutcome.HasErrors)
            {
                return new ToolResult
                {
                    Command = "apply",
                    Ok = false,
                    ExitCode = 1,
                    Diagnostics = planOutcome.Diagnostics
                };
            }

            if (req.DryRun)
            {
                var dryRes = new ToolResult { Command = "apply", Ok = true, ExitCode = 0 };
                dryRes.Data["dryRun"] = true;
                dryRes.Data["plan"] = planOutcome.Plan;
                dryRes.Data["actions"] = new List<string>
                {
                    $"Dry-run OK for project '{planOutcome.Plan.ProjectPathAbsolute}' (targetDevice: {planOutcome.Plan.TargetDevice ?? "auto-detect"})",
                    $"PLC changes: {planOutcome.Plan.HasPlcChanges} | HMI changes: {planOutcome.Plan.HasHmiChanges}",
                    $"Affected blocks ({planOutcome.Plan.AffectedBlockNames.Count}): {string.Join(", ", planOutcome.Plan.AffectedBlockNames)}",
                    $"Affected UDTs ({planOutcome.Plan.AffectedTypeNames.Count}): {string.Join(", ", planOutcome.Plan.AffectedTypeNames)}"
                };
                return dryRes;
            }

            return new ApplyOrchestrator().ExecuteApply(req, planOutcome.Plan);
        }

        private static ToolResult HandleDiff(string[] args)
        {
            var positionals = GetPositionalArgs(args, 1);
            if (positionals.Count != 2)
                throw new ArgumentException("Usage: tiagen diff <baseExportDir> <targetExportDir> [-o <report.md>] [--exit-code] [--json]");

            ExportDiffReport report = ExportDiffEngine.CompareDirectories(positionals[0], positionals[1]);

            bool exitCodeOnDiff = HasFlag(args, "--exit-code");
            var res = new ToolResult
            {
                Command = "diff",
                Ok = true,
                ExitCode = (exitCodeOnDiff && report.HasDifferences) ? 3 : 0
            };

            string outFile = GetOption(args, "-o") ?? GetOption(args, "--out");
            if (!string.IsNullOrWhiteSpace(outFile))
            {
                string absOut = Path.GetFullPath(outFile);
                string dir = Path.GetDirectoryName(absOut);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(absOut, ExportDiffEngine.RenderMarkdown(report), new UTF8Encoding(false));
                res.Artifacts.Add(absOut);
            }

            res.Data["diff"] = report;
            return res;
        }

        private static ToolResult HandleVerify(string[] args)
        {
            string projectPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen verify <project.ap17> [--attach] [--json]");

            return new ProjectInspector().Verify(projectPath, HasFlag(args, "--attach"));
        }

        private static ToolResult HandleInspect(string[] args)
        {
            string projectPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen inspect <project.ap17> [--attach] [--json]");

            return new ProjectInspector().Inspect(projectPath, HasFlag(args, "--attach"));
        }

        private static ToolResult HandleInspectLibrary(string[] args)
        {
            string libraryPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen inspect-library <library.al17> [--attach] [--json]");

            return new LibraryInspector().InspectLibrary(libraryPath, HasFlag(args, "--attach"));
        }

        private static ToolResult HandleTopology(string[] args)
        {
            string projectPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen topology <project.ap17> [--depth summary|tree] [--attach] [--json]");

            string depthRaw = GetOption(args, "--depth") ?? "summary";
            if (!Enum.TryParse(depthRaw, ignoreCase: true, out TopologyDepth depth))
                throw new ArgumentException($"Invalid --depth '{depthRaw}'. Allowed: summary, tree.");

            return new ProjectTopologyService().GetTopology(projectPath, depth, HasFlag(args, "--attach"));
        }

        private static ToolResult HandleExport(string[] args)
        {
            string projectPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen export <project.ap17> -o <outDir> [--device <pat>] [--group <pat>] [--plc|--hmi|--vfd|--io] [--all|--hardware|--plc-tags|--plc-types|--program-blocks|--technology-objects] [--block-group <pat>] [--block <pat>] [--compile-before-export] [--format raw|ai|both] [--attach] [--json]");

            string outDir = GetOption(args, "-o") ?? GetOption(args, "--out")
                ?? Path.Combine(Environment.CurrentDirectory, "tiagen-export");

            string formatRaw = GetOption(args, "--format") ?? "both";
            if (!Enum.TryParse(formatRaw, ignoreCase: true, out ExportFormat format))
                throw new ArgumentException($"Invalid --format '{formatRaw}'. Allowed: raw, ai, both.");

            var roles = new List<string>();
            if (HasFlag(args, "--plc")) roles.Add("PLC");
            if (HasFlag(args, "--hmi")) roles.Add("HMI");
            if (HasFlag(args, "--vfd")) roles.Add("VFD");
            if (HasFlag(args, "--io")) roles.Add("IO");

            var req = new ExportRequest
            {
                ProjectPath = projectPath,
                OutputDirectory = outDir,
                AttachRunning = HasFlag(args, "--attach"),
                Format = format,
                DevicePatterns = ExportSelector.SplitPatterns(GetOptions(args, "--device")),
                GroupPatterns = ExportSelector.SplitPatterns(GetOptions(args, "--group")),
                Roles = roles,
                AllScopes = HasFlag(args, "--all"),
                ExportHardware = HasFlag(args, "--hardware"),
                ExportPlcTags = HasFlag(args, "--plc-tags"),
                ExportPlcTypes = HasFlag(args, "--plc-types"),
                ExportProgramBlocks = HasFlag(args, "--program-blocks"),
                ExportTechnologyObjects = HasFlag(args, "--technology-objects"),
                ExportHmiTags = HasFlag(args, "--hmi-tags") || HasFlag(args, "--hmi-all"),
                ExportHmiConnections = HasFlag(args, "--hmi-connections") || HasFlag(args, "--hmi-all"),
                ExportHmiScreens = HasFlag(args, "--hmi-screens") || HasFlag(args, "--hmi-all"),
                ExportHmiScripts = HasFlag(args, "--hmi-scripts") || HasFlag(args, "--hmi-all"),
                ExportHmiTextLists = HasFlag(args, "--hmi-textlists") || HasFlag(args, "--hmi-all"),
                ExportHmiAlarms = HasFlag(args, "--hmi-alarms") || HasFlag(args, "--hmi-all"),
                ExportDriveParams = HasFlag(args, "--drive-params"),
                ExportCax = HasFlag(args, "--cax"),
                IncludeReadOnlyDriveParams = HasFlag(args, "--include-readonly-drive-params"),
                BlockGroupPatterns = ExportSelector.SplitPatterns(GetOptions(args, "--block-group")),
                BlockPatterns = ExportSelector.SplitPatterns(GetOptions(args, "--block")),
                IncludeSystemBlocks = HasFlag(args, "--include-system-blocks"),
                CompileBeforeExport = HasFlag(args, "--compile-before-export")
            };

            return new ProjectExporter().Export(req);
        }

        private static ToolResult HandleCax(string[] args)
        {
            if (args.Length < 2)
                throw new ArgumentException("Usage: tiagen cax <export|import> <project.ap17> ...");

            string sub = args[1].ToLowerInvariant();
            string projectPath = GetPositionalArg(args, 2)
                ?? throw new ArgumentException($"Usage: tiagen cax {sub} <project.ap17> ...");

            bool attach = HasFlag(args, "--attach");

            if (sub == "export")
            {
                string outAml = GetOption(args, "-o") ?? GetOption(args, "--out") ?? GetOption(args, "--aml");
                if (string.IsNullOrWhiteSpace(outAml))
                {
                    string baseName = Path.GetFileNameWithoutExtension(projectPath);
                    outAml = Path.Combine(Environment.CurrentDirectory, baseName + ".aml");
                }
                string deviceName = GetOption(args, "--device");
                return CaxService.ExportStandalone(projectPath, outAml, deviceName, attach);
            }

            if (sub == "import")
            {
                string inAml = GetOption(args, "--aml") ?? GetOption(args, "-i") ?? GetOption(args, "--in");
                if (string.IsNullOrWhiteSpace(inAml))
                    throw new ArgumentException("Usage: tiagen cax import <project.ap17> --aml <file.aml> [--option OverwriteTiaDevice|RetainTiaDevice|MoveToParkingLot] [--no-save] [--attach] [--json]");

                string optName = GetOption(args, "--option") ?? "OverwriteTiaDevice";
                bool save = !HasFlag(args, "--no-save");
                return CaxService.ImportStandalone(projectPath, inAml, optName, save, attach);
            }

            throw new ArgumentException($"Unknown cax subcommand '{sub}'. Allowed: export, import.");
        }

        private static ToolResult HandleCompileLad(string[] args, int tiaMajorVersion)
        {
            string ladPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen compile-lad <block.lad.json> [-o <out.xml>] [--json]");

            string absIn = Path.GetFullPath(ladPath);
            LadBlockSpec spec = LadValidator.LoadFromFile(absIn);
            var issues = LadValidator.Validate(spec, absIn);

            var res = new ToolResult
            {
                Command = "compile-lad",
                Diagnostics = issues,
                Ok = issues.Count == 0,
                ExitCode = issues.Count == 0 ? 0 : 1
            };

            if (!res.Ok) return res;

            string xml = LadXmlGenerator.GenerateXml(spec, tiaMajorVersion);
            string outArg = GetOption(args, "-o") ?? GetOption(args, "--out");
            string outFile = !string.IsNullOrWhiteSpace(outArg)
                ? Path.GetFullPath(outArg)
                : Path.Combine(Path.GetDirectoryName(absIn) ?? Environment.CurrentDirectory, spec.Name + ".xml");

            string outDir = Path.GetDirectoryName(outFile);
            if (!string.IsNullOrWhiteSpace(outDir))
                Directory.CreateDirectory(outDir);

            File.WriteAllText(outFile, xml, new UTF8Encoding(false));
            res.Artifacts.Add(outFile);
            DiagnosticIssue timingNotice = CyclicInterruptTiming.CheckXmlOnly(spec);
            if (timingNotice != null) res.Diagnostics.Add(timingNotice);
            res.Data["blockName"] = spec.Name;
            res.Data["blockType"] = spec.BlockType;
            res.Data["networkCount"] = spec.Networks.Count;
            res.Data["outputXml"] = outFile;
            return res;
        }

        private static ToolResult HandleExportBlocks(string[] args)
        {
            string projectPath = GetPositionalArg(args, 1)
                ?? throw new ArgumentException("Usage: tiagen export-blocks <project.ap17> -o <outDir> [--attach] [--json]");

            string outDir = GetOption(args, "-o") ?? GetOption(args, "--out") ?? Path.Combine(Environment.CurrentDirectory, "exported-blocks");
            return new BlockExporter().ExportBlocks(projectPath, outDir, HasFlag(args, "--attach"));
        }

        private static void EmitResult(ToolResult result, bool asJson)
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
                Console.WriteLine($"  PublicAPI : {doc.ResolvedPublicApiDirectory ?? "(not found)"}{bindingNote}");
                Console.WriteLine($"  Whitelist : {(doc.Whitelist?.IsValid == true ? "Valid" : "Missing/Stale")} | Openness Group: {(doc.IsInOpennessUserGroup ? "Yes" : "No")}");
                foreach (string w in doc.Warnings)
                    Console.WriteLine($"  [Warning] {w}");
            }
            else if (result.Ok && result.Data.TryGetValue("topology", out object topoObj) && topoObj is ProjectTopologyReport topo)
            {
                PrintTopologyHuman(topo);
            }
            else if (result.Ok && result.Data.TryGetValue("diff", out object diffObj) && diffObj is ExportDiffReport diff)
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
            }
            foreach (var art in result.Artifacts)
                Console.WriteLine($"  Artifact: {art}");
        }

        private static void PrintTopologyHuman(ProjectTopologyReport topo)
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

        private static bool HasFlag(string[] args, string flag) =>
            args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

        private static string GetOption(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        private static List<string> GetOptions(string[] args, string name)
        {
            var values = new List<string>();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    values.Add(args[i + 1]);
            return values;
        }

        private static readonly HashSet<string> ValueOptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "-o", "--out", "-i", "--in", "--aml", "--option", "--tia", "--depth", "--format",
            "--device", "--group", "--block-group", "--block",
            "--patch", "--file", "--target-group", "--set-start-value", "--tag", "--delete-block", "--backup", "--timeout", "--kind", "--tia-api-dir"
        };

        private static List<string> GetPositionalArgs(string[] args, int startIndex)
        {
            var positionals = new List<string>();
            for (int i = startIndex; i < args.Length; i++)
            {
                if (ValueOptions.Contains(args[i]))
                {
                    i++;
                    continue;
                }
                if (!args[i].StartsWith("-"))
                    positionals.Add(args[i]);
            }
            return positionals;
        }

        private static string GetPositionalArg(string[] args, int startIndex)
        {
            var positionals = GetPositionalArgs(args, startIndex);
            if (positionals.Count > 1)
            {
                throw new ArgumentException(
                    $"Unexpected extra argument '{positionals[1]}'. If your file path contains spaces, wrap it in quotes (e.g. 'D:\\Path With Spaces\\Project.ap17').");
            }
            return positionals.Count == 1 ? positionals[0] : null;
        }

        private static string GetToolVersion()
        {
            var assembly = Assembly.GetExecutingAssembly();
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString(3)
                ?? "unknown";
        }

        private static void PrintHelp()
        {
            Console.WriteLine($"tiagen v{GetToolVersion()} - TIA Portal V17-V20 Project Generator, Incremental Patcher, AI Exporter & MCP Server");
            Console.WriteLine("Commands:");
            Console.WriteLine("  --version | -v");
            Console.WriteLine("  doctor [--tia 17..20] [--tia-api-dir <dir>] [--json]");
            Console.WriteLine("  setup whitelist [--tia 17..20|all]");
            Console.WriteLine("  capabilities [--json]");
            Console.WriteLine("  schema [--kind manifest|lad|patch|all] [-o <file|dir>]");
            Console.WriteLine("  mcp [--tia 17..20]");
            Console.WriteLine("  plan <manifest.json> [-o <dir>] [--json]");
            Console.WriteLine("  build <manifest.json> [--ui] [--attach] [--tia 17..20] [--json]");
            Console.WriteLine("  apply <project.ap17..20> [--device <name>] [--patch <patch.json>] [--file <src> ...] [--target-group <grp>]");
            Console.WriteLine("        [--set-start-value <DB.Member=Val> ...] [--tag <Table:Name:Type:Addr> ...] [--delete-block <name> ...]");
            Console.WriteLine("        [--dry-run] [--backup <path.zap> | --no-backup] [--allow-protected] [--allow-safety]");
            Console.WriteLine("        [--timeout <sec>] [--no-compile] [--no-save] [--save-on-error] [--ui] [--attach] [--json]");
            Console.WriteLine("  diff <baseExportDir> <targetExportDir> [-o <report.md>] [--exit-code] [--json]");
            Console.WriteLine("  verify <project.ap17..20> [--attach] [--json]");
            Console.WriteLine("  inspect <project.ap17..20> [--attach] [--json]");
            Console.WriteLine("  inspect-library <library.al17..20> [--attach] [--json]");
            Console.WriteLine("  topology <project.ap17..20> [--depth summary|tree] [--attach] [--json]");
            Console.WriteLine("  export <project.ap17..20> -o <outDir> [filters] [scopes] [--compile-before-export] [--format raw|ai|both] [--attach] [--json]");
            Console.WriteLine("      Filters: --device <pat>  --group <pat>  --plc  --hmi  --vfd  --io  --block-group <pat>  --block <pat>");
            Console.WriteLine("      PLC:     --all  --hardware  --plc-tags  --plc-types  --program-blocks  --technology-objects  --include-system-blocks  --compile-before-export");
            Console.WriteLine("      HMI/VFD: --hmi-all  --hmi-tags  --hmi-connections  --hmi-screens  --hmi-scripts  --hmi-textlists  --hmi-alarms  --drive-params  --include-readonly-drive-params  --cax");
            Console.WriteLine("  cax export <project.ap17..20> -o <out.aml> [--device <name>] [--attach] [--json]");
            Console.WriteLine("  cax import <project.ap17..20> --aml <in.aml> [--option OverwriteTiaDevice|RetainTiaDevice|MoveToParkingLot] [--no-save] [--attach] [--json]");
            Console.WriteLine("  compile-lad <block.lad.json> [-o <out.xml>] [--json]");
            Console.WriteLine("  export-blocks <project.ap17..20> -o <outDir> [--attach] [--json]");
            Console.WriteLine("Exit codes: 0=OK, 1=Error/Guard/Timeout, 2=TIA Compiler Error, 3=Diff Found (--exit-code)");
        }
    }
}
