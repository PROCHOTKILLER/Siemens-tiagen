using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Schema;
using TiaGen.Openness.Executors;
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

            bool asJson = HasFlag(args, "--json");
            var sw = Stopwatch.StartNew();
            string cmd = args[0].ToLowerInvariant();
            ToolResult result;

            try
            {
                switch (cmd)
                {
                    case "doctor":
                        result = HandleDoctor(tiaMajorVersion);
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
                        Console.WriteLine(CapabilitiesProvider.GetManifestSchemaSummaryJson());
                        return 0;
                    case "plan":
                        result = HandlePlan(args);
                        break;
                    case "build":
                        result = HandleBuild(args);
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

        private static ToolResult HandleDoctor(int tiaMajorVersion)
        {
            string exePath = Assembly.GetEntryAssembly().Location;
            DoctorReport report = EnvironmentDoctor.Run(exePath, tiaMajorVersion);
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
                throw new ArgumentException("Usage: tiagen setup whitelist [--tia 17]");

            string exePath = Assembly.GetEntryAssembly().Location;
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
            string manifestPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("-"))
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
            string manifestPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("-"))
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

        private static ToolResult HandleVerify(string[] args)
        {
            string projectPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("-"))
                ?? throw new ArgumentException("Usage: tiagen verify <project.ap17> [--attach] [--json]");

            return new ProjectInspector().Verify(projectPath, HasFlag(args, "--attach"));
        }

        private static ToolResult HandleInspect(string[] args)
        {
            string projectPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("-"))
                ?? throw new ArgumentException("Usage: tiagen inspect <project.ap17> [--attach] [--json]");

            return new ProjectInspector().Inspect(projectPath, HasFlag(args, "--attach"));
        }

        private static ToolResult HandleInspectLibrary(string[] args)
        {
            string libraryPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("-"))
                ?? throw new ArgumentException("Usage: tiagen inspect-library <library.al17> [--attach] [--json]");

            return new LibraryInspector().InspectLibrary(libraryPath, HasFlag(args, "--attach"));
        }

        private static ToolResult HandleCompileLad(string[] args, int tiaMajorVersion)
        {
            string ladPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("-"))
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
            res.Data["blockName"] = spec.Name;
            res.Data["blockType"] = spec.BlockType;
            res.Data["networkCount"] = spec.Networks.Count;
            res.Data["outputXml"] = outFile;
            return res;
        }

        private static ToolResult HandleExportBlocks(string[] args)
        {
            string projectPath = args.Skip(1).FirstOrDefault(a => !a.StartsWith("-"))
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

        private static bool HasFlag(string[] args, string flag) =>
            args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

        private static string GetOption(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        private static void PrintHelp()
        {
            Console.WriteLine("tiagen — TIA Portal V17 Project Generator (Openness Host)");
            Console.WriteLine("Commands:");
            Console.WriteLine("  doctor [--tia 17] [--json]");
            Console.WriteLine("  setup whitelist [--tia 17]");
            Console.WriteLine("  capabilities [--json]");
            Console.WriteLine("  schema");
            Console.WriteLine("  plan <manifest.json> [-o <dir>] [--json]");
            Console.WriteLine("  build <manifest.json> [--ui] [--attach] [--tia 17] [--json]");
            Console.WriteLine("  verify <project.ap17> [--attach] [--json]");
            Console.WriteLine("  inspect <project.ap17> [--attach] [--json]");
            Console.WriteLine("  inspect-library <library.al17> [--attach] [--json]");
            Console.WriteLine("  compile-lad <block.lad.json> [-o <out.xml>] [--json]");
            Console.WriteLine("  export-blocks <project.ap17> -o <outDir> [--attach] [--json]");
        }
    }
}
