using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using TiaGen.Core.IO;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Cax;
using TiaGen.Openness.Libraries;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Executors
{
    /// <summary>
    /// Builds a project from a manifest. Everything except the changes themselves (project, libraries, CAx, cyclic
    /// OB timing, compilation, save, archive) must run outside ExclusiveAccess / Transaction.
    /// </summary>
    public sealed class BuildOrchestrator
    {
        private readonly PlcSoftwareExecutor _plcExecutor = new PlcSoftwareExecutor();
        private readonly HmiSoftwareExecutor _hmiExecutor = new HmiSoftwareExecutor();

        /// <param name="backup">Archive an existing project before changing it; used only by mode 'OpenExisting'.</param>
        public ToolResult ExecuteBuild(ExecutionPlan plan, bool forceUi, bool attachRunning, bool backup)
        {
            var tia = plan.Manifest.Tia;
            bool withUi = forceUi || string.Equals(tia.Mode, "WithUserInterface", StringComparison.OrdinalIgnoreCase);

            // [INTENT AND RATIONALE] An existing project selects the instance to attach to; a new one is not open anywhere yet.
            string attachTarget = ProjectPreparer.IsOpenExisting(plan) ? plan.ExpectedProjectFileAbsolute : null;

            return ProjectOperation.RunInSession("build", null, null, attachRunning,
                (session, result) => Build(session, plan, backup, result), withUi, tia.DisableGlobalSearch, attachTarget);
        }

        private void Build(TiaSession session, ExecutionPlan plan, bool backup, ToolResult result)
        {
            result.Data["saved"] = false;
            ExistingProjectFolder replaced = null;
            ProjectHandle handle = null;
            try
            {
                handle = ProjectPreparer.OpenOrCreate(session, plan, out replaced);
                if (ProjectPreparer.IsOpenExisting(plan))
                {
                    handle.EnsureNoUnsavedChanges();
                    if (backup) ProjectBackup.Create(handle.Project, null, result);
                }
                BuildProject(session, handle.Project, plan, result);
            }
            finally
            {
                handle?.CloseIfOpenedHere(result);
                SettleReplacedProject(replaced, result);
            }
        }

        private void BuildProject(TiaSession session, Project project, ExecutionPlan plan, ToolResult result)
        {
            ProjectPreparer.ApplyOptions(project, plan, result.Diagnostics);
            ImportCax(project, plan, result);

            List<string> compileTargets;
            using (var libraries = new GlobalLibraryRegistry(project, result.Diagnostics))
            {
                libraries.OpenGlobalLibraries(session.Portal, plan.ResolvedLibraries);
                compileTargets = ApplyManifest(session, project, plan, libraries, result.Diagnostics);
            }

            ApplyCyclicTimings(project, plan, result);
            Compile(project, compileTargets, result);

            project.Save();
            result.Data["saved"] = true;
            result.Data["projectPath"] = project.Path.FullName;
            result.Artifacts.Add(project.Path.FullName);

            Archive(project, plan, result);

            bool compileOk = result.Compiler == null || !result.Compiler.HasErrors;
            result.Ok = compileOk;
            result.ExitCode = compileOk ? 0 : 2;
        }

        private static void ImportCax(Project project, ExecutionPlan plan, ToolResult result)
        {
            if (string.IsNullOrWhiteSpace(plan.AmlImportFileAbsolute)) return;

            string logPath = Path.Combine(plan.TargetDirectoryAbsolute, $"{plan.ProjectName}.cax-import.log");
            CaxOperationSummary summary = CaxService.ImportIntoProject(
                project, plan.AmlImportFileAbsolute, plan.Manifest.Hardware?.AmlImportOptions, logPath);

            result.Data["caxImport"] = summary;
            if (File.Exists(summary.LogFile)) result.Artifacts.Add(summary.LogFile);
            if (!summary.Succeeded)
            {
                throw new ToolException("CAX_IMPORT_FAILED",
                    TextFormat.Format(OpennessText.Build_CaxImportFailed, plan.AmlImportFileAbsolute, summary.LogFile), summary.LogFile);
            }
        }

        /// <summary>All mutations in one transaction: an exception rolls back every change.</summary>
        /// <returns>Names of the devices to compile.</returns>
        private List<string> ApplyManifest(
            TiaSession session, Project project, ExecutionPlan plan, GlobalLibraryRegistry libraries, List<DiagnosticIssue> warnings)
        {
            var compileTargets = new List<string>();
            using (ExclusiveAccess access = session.Portal.ExclusiveAccess("TiaGen Build: " + plan.ProjectName))
            using (Transaction tx = access.Transaction(project, "TiaGen Apply Manifest"))
            {
                Dictionary<string, Device> devices = new HardwareExecutor().Apply(
                    project, plan.Manifest.Hardware, plan.ResolvedDeviceSettings, libraries, warnings);

                foreach (ResolvedPlcPlan plcPlan in PlcPlans(plan))
                {
                    Device device = FindTarget(project, devices, plcPlan.TargetDevice, "PLC");
                    PlcSoftware plc = _plcExecutor.FindPlcSoftware(device)
                        ?? throw new ToolException("TARGET_DEVICE_NO_SOFTWARE", TextFormat.Format(OpennessText.Device_NoPlcSoftware, device.Name));

                    _plcExecutor.Apply(project, plc, plcPlan, plan, libraries, warnings);
                    AddCompileTarget(compileTargets, device, plcPlan.Options == null || plcPlan.Options.Compile);
                }

                // [INTENT AND RATIONALE] Before the HMI stations, whose screens refer to the graphics by name.
                foreach (string graphicFile in plan.GraphicsFiles)
                    project.Graphics.Import(new FileInfo(graphicFile), ImportOptions.Override);

                foreach (ResolvedHmiPlan hmiPlan in plan.ResolvedHmis ?? new List<ResolvedHmiPlan>())
                {
                    if (string.IsNullOrWhiteSpace(hmiPlan.TargetDevice)) continue;

                    Device device = FindTarget(project, devices, hmiPlan.TargetDevice, "HMI");
                    object hmi = _hmiExecutor.FindHmiSoftware(device)
                        ?? throw new ToolException("TARGET_DEVICE_NO_SOFTWARE",
                            TextFormat.Format(OpennessText.Device_NoHmiSoftwareTarget, device.Name));

                    _hmiExecutor.Apply(project, hmi, hmiPlan, plan, libraries, warnings);
                    AddCompileTarget(compileTargets, device, hmiPlan.Options == null || hmiPlan.Options.Compile);
                }

                tx.CommitOnDispose();
            }
            return compileTargets;
        }

        private static Device FindTarget(Project project, Dictionary<string, Device> created, string name, string kind)
        {
            return created.TryGetValue(name, out Device device)
                ? device
                : DeviceFinder.ResolveTarget(project, name, kind, null);
        }

        private static void AddCompileTarget(List<string> targets, Device device, bool compile)
        {
            if (compile && !targets.Exists(name => string.Equals(name, device.Name, StringComparison.OrdinalIgnoreCase)))
                targets.Add(device.Name);
        }

        // [WARNINGS AND CONSEQUENCES] The import cannot carry the timing of cyclic OBs, and setting it must stay outside the transaction.
        private void ApplyCyclicTimings(Project project, ExecutionPlan plan, ToolResult result)
        {
            var timings = new List<CyclicTimingReading>();
            foreach (ResolvedPlcPlan plcPlan in PlcPlans(plan))
            {
                Device device = DeviceFinder.Find(project, plcPlan.TargetDevice);
                PlcSoftware plc = device == null ? null : _plcExecutor.FindPlcSoftware(device);
                if (plc != null) result.Diagnostics.AddRange(_plcExecutor.ApplyCyclicTimings(plc, plcPlan, timings));
            }
            if (timings.Count > 0) result.Data["cyclicTimings"] = timings;
        }

        private static void Compile(Project project, List<string> deviceNames, ToolResult result)
        {
            var perDevice = new Dictionary<string, CompilerSummary>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in deviceNames)
            {
                Device device = DeviceFinder.Find(project, name);
                CompilerSummary summary = device == null ? null : ProjectCompiler.Compile(device);
                if (summary == null) continue;

                perDevice[name] = summary;
                result.Compiler = CompilerSummaryMerger.Merge(result.Compiler, summary, name);
            }

            result.Data["compiledDevices"] = deviceNames;
            if (perDevice.Count > 1) result.Data["compilers"] = perDevice;
        }

        private static void Archive(Project project, ExecutionPlan plan, ToolResult result)
        {
            var archive = plan.Manifest.Project.Archive;
            if (archive == null || !archive.Enabled) return;

            string fileName = string.IsNullOrWhiteSpace(archive.FileName)
                ? $"{plan.ProjectName}.zap{plan.TiaMajorVersion}"
                : archive.FileName;
            ProjectArchivationMode mode = string.Equals(archive.Mode, "Compressed", StringComparison.OrdinalIgnoreCase)
                ? ProjectArchivationMode.Compressed
                : ProjectArchivationMode.DiscardRestorableDataAndCompressed;

            ProjectBackup.ArchiveReplacing(project, new DirectoryInfo(plan.TargetDirectoryAbsolute), fileName, mode);
            result.Artifacts.Add(Path.Combine(plan.TargetDirectoryAbsolute, fileName));
        }

        /// <summary>The previous project is removed only when the new one is saved; otherwise the user is told where it is.</summary>
        private static void SettleReplacedProject(ExistingProjectFolder replaced, ToolResult result)
        {
            if (replaced == null) return;

            string removalFailure = null;
            if (Equals(result.Data["saved"], true))
            {
                try
                {
                    replaced.Discard();
                    return;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    removalFailure = ex.Message;
                }
            }

            result.Data["previousProject"] = replaced.MovedTo;
            result.Diagnostics.Add(new DiagnosticIssue
            {
                Code = "PREVIOUS_PROJECT_KEPT",
                Severity = DiagnosticSeverity.Warning,
                Message = removalFailure == null
                    ? TextFormat.Format(OpennessText.Build_PreviousKeptUnfinished, replaced.MovedTo)
                    : TextFormat.Format(OpennessText.Build_PreviousNotRemoved, replaced.MovedTo, removalFailure),
                Path = replaced.MovedTo
            });
        }

        private static IEnumerable<ResolvedPlcPlan> PlcPlans(ExecutionPlan plan)
        {
            return (plan.ResolvedPlcs ?? new List<ResolvedPlcPlan>()).FindAll(p => !string.IsNullOrWhiteSpace(p.TargetDevice));
        }
    }
}
