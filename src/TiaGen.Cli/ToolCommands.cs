using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TiaGen.Core.Apply;
using TiaGen.Core.Diff;
using TiaGen.Core.IO;
using TiaGen.Core.Json;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Core.Schema;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Runtime;

namespace TiaGen.Cli
{
    /// <summary>Commands that the console and the MCP server share, so both behave the same.</summary>
    internal static class ToolCommands
    {
        public static ToolResult Doctor(int tiaMajorVersion, string publicApiDirectory = null)
        {
            DoctorReport report = EnvironmentDoctor.Run(ExecutablePath, tiaMajorVersion, publicApiDirectory);
            ToolResult result = Result("doctor", report.Ready);
            result.Data["report"] = report;
            return result;
        }

        public static ToolResult SetupWhitelist(int tiaMajorVersion)
        {
            WhitelistStatus status = WhitelistManager.WriteWhitelistEntry(ExecutablePath, tiaMajorVersion);
            ToolResult result = Result("setup whitelist", status.IsValid);
            result.Data["whitelist"] = status;
            return result;
        }

        public static ToolResult SetupWhitelistForAllVersions()
        {
            var versions = OpennessRegistryLocator.DetectInstalledSupportedMajorVersions();
            if (versions.Count == 0)
                throw new InvalidOperationException(CliText.Whitelist_NoInstallation);

            var statuses = WhitelistManager.WriteWhitelistEntries(ExecutablePath, versions);
            ToolResult result = Result("setup whitelist", statuses.All(s => s.IsValid));
            result.Data["whitelists"] = statuses;
            result.Data["actions"] = statuses
                .Select(s => TextFormat.Format(s.IsValid ? CliText.Whitelist_Added : CliText.Whitelist_Failed, s.TiaMajorVersion))
                .ToList();
            return result;
        }

        public static ToolResult Capabilities()
        {
            ToolResult result = Result("capabilities", true);
            result.Data = CapabilitiesProvider.GetCapabilities();
            return result;
        }

        public static ToolResult Plan(string manifestPath, string outputDirectory = null)
        {
            PlanOutcome outcome = CreatePlan(manifestPath);
            ToolResult result = Result("plan", !outcome.HasErrors, outcome.Diagnostics);
            result.Data["plan"] = outcome.Plan;

            if (result.Ok && !string.IsNullOrWhiteSpace(outputDirectory))
            {
                string planFile = Path.Combine(Path.GetFullPath(outputDirectory), "plan.json");
                AtomicFile.WriteAllText(planFile, ReportJson.Serialize(outcome.Plan, indented: true, skipNulls: false));
                result.Artifacts.Add(planFile);
            }
            return result;
        }

        public static ToolResult Build(string manifestPath, bool forceUi, bool attach, bool backup)
        {
            PlanOutcome outcome = CreatePlan(manifestPath);
            if (outcome.HasErrors) return Result("build", false, outcome.Diagnostics);

            ToolResult result = new BuildOrchestrator().ExecuteBuild(outcome.Plan, forceUi, attach, backup);
            result.Diagnostics.InsertRange(0, outcome.Diagnostics);
            return result;
        }

        public static ToolResult Apply(ApplyRequest request)
        {
            ApplyPlanOutcome outcome = ApplyPatchPlanner.BuildPlan(request);
            if (outcome.HasErrors) return Result("apply", false, outcome.Diagnostics);
            if (request.DryRun) return DescribeDryRun(outcome);

            ToolResult result = new ApplyOrchestrator().ExecuteApply(request, outcome.Plan);
            result.Diagnostics.InsertRange(0, outcome.Diagnostics);
            return result;
        }

        public static ToolResult Diff(string baseDirectory, string targetDirectory, string markdownPath, bool exitCodeOnDiff)
        {
            ExportDiffReport report = ExportDiffEngine.CompareDirectories(baseDirectory, targetDirectory);

            // [WARNINGS AND CONSEQUENCES] An incomplete comparison must not look like "no differences".
            ToolResult result = Result("diff", report.Problems.Count == 0,
                report.Problems.Select(p => Error("DIFF_INCOMPLETE", p)).ToList());
            if (result.Ok && exitCodeOnDiff && report.HasDifferences) result.ExitCode = 3;
            result.Data["diff"] = report;

            if (!string.IsNullOrWhiteSpace(markdownPath))
            {
                string file = Path.GetFullPath(markdownPath);
                AtomicFile.WriteAllText(file, ExportDiffEngine.RenderMarkdown(report));
                result.Artifacts.Add(file);
            }
            return result;
        }

        public static ToolResult CompileLad(string ladPath, string outputPath, int tiaMajorVersion)
        {
            string input = Path.GetFullPath(ladPath);
            LadBlockSpec spec = LadValidator.LoadFromFile(input);
            List<DiagnosticIssue> issues = LadValidator.Validate(spec, input);
            if (issues.Count > 0) return Result("compile-lad", false, issues);

            string output = string.IsNullOrWhiteSpace(outputPath)
                ? Path.Combine(Path.GetDirectoryName(input), spec.Name + ".xml")
                : Path.GetFullPath(outputPath);
            AtomicFile.WriteAllText(output, LadXmlGenerator.GenerateXml(spec, tiaMajorVersion));

            ToolResult result = Result("compile-lad", true);
            result.Artifacts.Add(output);
            DiagnosticIssue timingNotice = CyclicInterruptTiming.CheckXmlOnly(spec);
            if (timingNotice != null) result.Diagnostics.Add(timingNotice);
            result.Data["blockName"] = spec.Name;
            result.Data["blockType"] = spec.BlockType;
            result.Data["networkCount"] = spec.Networks.Count;
            result.Data["outputXml"] = output;
            return result;
        }

        public static DiagnosticIssue Error(string code, string message) =>
            new DiagnosticIssue { Code = code, Severity = DiagnosticSeverity.Error, Message = message };

        public static ToolResult Result(string command, bool ok, List<DiagnosticIssue> diagnostics = null) =>
            new ToolResult
            {
                Command = command,
                Ok = ok,
                ExitCode = ok ? 0 : 1,
                Diagnostics = diagnostics ?? new List<DiagnosticIssue>()
            };

        private static string ExecutablePath => Assembly.GetEntryAssembly().Location;

        private static PlanOutcome CreatePlan(string manifestPath)
        {
            ProjectManifest manifest = ManifestLoader.LoadFromFile(manifestPath, out string manifestDirectory);
            return new ProjectPlanner().CreatePlan(manifest, manifestDirectory);
        }

        private static ToolResult DescribeDryRun(ApplyPlanOutcome outcome)
        {
            ResolvedApplyPlan plan = outcome.Plan;
            ToolResult result = Result("apply", true, outcome.Diagnostics);
            result.Data["dryRun"] = true;
            result.Data["plan"] = plan;
            result.Data["actions"] = new List<string>
            {
                TextFormat.Format(CliText.DryRun_Project, plan.ProjectPathAbsolute, plan.TargetDevice ?? CliText.DryRun_AutoDetect),
                TextFormat.Format(CliText.DryRun_Changes, plan.HasPlcChanges, plan.HasHmiChanges),
                TextFormat.Format(CliText.DryRun_Blocks, plan.AffectedBlockNames.Count, string.Join(", ", plan.AffectedBlockNames)),
                TextFormat.Format(CliText.DryRun_Types, plan.AffectedTypeNames.Count, string.Join(", ", plan.AffectedTypeNames))
            };
            return result;
        }
    }
}
