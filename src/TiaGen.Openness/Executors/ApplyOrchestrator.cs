using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using TiaGen.Core.Apply;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Core.Runtime;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Executors
{
    /// <summary>
    /// Applies incremental changes (blocks, LAD JSON, tags, DB start values, TOs, HMI artifacts)
    /// to an existing TIA Portal project with automatic .zapXX backup, Safety/Know-How protection guards,
    /// atomic transaction, and selective post-apply compilation.
    /// </summary>
    public sealed class ApplyOrchestrator
    {
        private static string NothingChanged => OpennessText.Apply_ProjectNotChanged;

        private static readonly TimeSpan TimeoutGrace = TimeSpan.FromSeconds(60);

        private readonly PlcSoftwareExecutor _plcExecutor = new PlcSoftwareExecutor();
        private readonly HmiSoftwareExecutor _hmiExecutor = new HmiSoftwareExecutor();

        public ToolResult ExecuteApply(ApplyRequest request, ResolvedApplyPlan plan)
        {
            if (request.TimeoutSeconds.HasValue && request.TimeoutSeconds.Value > 0)
            {
                return TimeLimitedOperation.Run("apply", token => Execute(request, plan, token),
                    TimeSpan.FromSeconds(request.TimeoutSeconds.Value), TimeoutGrace);
            }
            return Execute(request, plan, CancellationToken.None);
        }

        private ToolResult Execute(ApplyRequest request, ResolvedApplyPlan plan, CancellationToken token)
        {
            return ProjectOperation.Run("apply", plan.ProjectPathAbsolute, request.AttachRunning,
                (session, handle, result) => ApplyToProject(session, handle, request, plan, token, result), request.ForceUi);
        }

        private void ApplyToProject(
            TiaSession session,
            ProjectHandle handle,
            ApplyRequest request,
            ResolvedApplyPlan plan,
            CancellationToken token,
            ToolResult result)
        {
            Project project = handle.Project;
            var actions = new List<string>();
            result.Data["actions"] = actions;
            result.Data["saved"] = false;
            result.Data["projectPath"] = project.Path.FullName;
            result.Data["affectedBlocks"] = plan.AffectedBlockNames;

            handle.EnsureNoUnsavedChanges();

            // [INTENT AND RATIONALE] Targets and guards come first: a refused change must not cost the time of a backup.
            Targets targets = ResolveTargets(project, plan);
            if (targets.Plc != null)
                BlockProtectionGuard.Check(targets.Plc, plan, request.AllowProtected, request.AllowSafety);

            TimeLimitedOperation.ThrowIfExpired(token, OpennessText.Apply_PhaseBackup, NothingChanged);
            if (request.BackupEnabled)
            {
                string backup = ProjectBackup.Create(project, request.BackupPath, result);
                actions.Add(TextFormat.Format(OpennessText.Apply_BackupCreated, Path.GetFileName(backup)));
            }

            TimeLimitedOperation.ThrowIfExpired(token, OpennessText.Apply_PhaseChanges, NothingChanged);
            ApplyInTransaction(session, project, plan, targets, SyntheticPlanFor(project, request), token, result.Diagnostics, actions);

            // [WARNINGS AND CONSEQUENCES] From here on the changes are in the open project; the file on disk changes only with Save.
            string unsavedState = handle.OpenedHere
                ? OpennessText.Apply_ProjectFileNotChanged
                : OpennessText.Apply_ChangesNotSaved;

            TimeLimitedOperation.ThrowIfExpired(token, OpennessText.Apply_PhaseCyclicTiming, unsavedState);
            ApplyCyclicTimings(project, plan, targets, result);

            var compiled = targets.DeviceNames();
            result.Data["targetDevices"] = compiled;
            if (request.Compile)
            {
                foreach (string deviceName in compiled)
                {
                    TimeLimitedOperation.ThrowIfExpired(token, TextFormat.Format(OpennessText.Apply_PhaseCompilation, deviceName), unsavedState);
                    Device device = DeviceFinder.Find(project, deviceName);
                    if (device != null)
                        result.Compiler = CompilerSummaryMerger.Merge(result.Compiler, ProjectCompiler.Compile(device), deviceName);
                }
            }

            bool compileOk = result.Compiler == null || !result.Compiler.HasErrors;
            result.Ok = compileOk;
            result.ExitCode = compileOk ? 0 : 2;

            TimeLimitedOperation.ThrowIfExpired(token, OpennessText.Apply_PhaseSaving, unsavedState);
            Save(project, request, compileOk, unsavedState, actions, result);
        }

        private static void Save(
            Project project, ApplyRequest request, bool compileOk, string unsavedState, List<string> actions, ToolResult result)
        {
            if (request.Save && (compileOk || request.SaveOnCompileError))
            {
                project.Save();
                result.Data["saved"] = true;
                actions.Add(OpennessText.Apply_ProjectSaved);
                return;
            }

            actions.Add(TextFormat.Format(
                request.Save ? OpennessText.Apply_SaveSkippedErrors : OpennessText.Apply_SaveSkippedNoSave, unsavedState));
        }

        private Targets ResolveTargets(Project project, ResolvedApplyPlan plan)
        {
            var targets = new Targets();
            if (plan.HasPlcChanges)
            {
                targets.PlcDevice = DeviceFinder.ResolveTarget(project, plan.PlcPlan?.TargetDevice ?? plan.TargetDevice, "PLC",
                    d => _plcExecutor.FindPlcSoftware(d) != null);
                targets.Plc = _plcExecutor.FindPlcSoftware(targets.PlcDevice)
                    ?? throw new ToolException("TARGET_DEVICE_NO_SOFTWARE", TextFormat.Format(OpennessText.Device_NoPlcSoftware, targets.PlcDevice.Name));
            }

            if (plan.HasHmiChanges)
            {
                targets.HmiDevice = DeviceFinder.ResolveTarget(project, plan.HmiPlan?.TargetDevice ?? plan.TargetDevice, "HMI",
                    d => _hmiExecutor.FindHmiSoftware(d) != null);
                targets.Hmi = _hmiExecutor.FindHmiSoftware(targets.HmiDevice)
                    ?? throw new ToolException("TARGET_DEVICE_NO_SOFTWARE", TextFormat.Format(OpennessText.Device_NoHmiSoftware, targets.HmiDevice.Name));
            }
            return targets;
        }

        /// <summary>All mutations in one transaction: an exception before the commit leaves the project untouched.</summary>
        private void ApplyInTransaction(
            TiaSession session,
            Project project,
            ResolvedApplyPlan plan,
            Targets targets,
            ExecutionPlan syntheticPlan,
            CancellationToken token,
            List<DiagnosticIssue> warnings,
            List<string> actions)
        {
            using (ExclusiveAccess access = session.Portal.ExclusiveAccess("TiaGen Apply: " + project.Name))
            using (Transaction tx = access.Transaction(project, "TiaGen Incremental Apply"))
            {
                if (targets.Plc != null)
                {
                    DeleteBlocks(targets, plan.DeleteBlocks, actions, warnings);
                    _plcExecutor.Apply(project, targets.Plc, plan.PlcPlan, syntheticPlan, libraries: null, warnings: warnings);
                    actions.Add(TextFormat.Format(OpennessText.Apply_PlcChanged, targets.PlcDevice.Name));
                }

                if (targets.Hmi != null)
                {
                    HmiItemDeleter.DeleteScreens(targets.Hmi, plan.DeleteScreens, targets.HmiDevice.Name, actions, warnings);
                    HmiItemDeleter.DeletePopups(targets.Hmi, plan.DeletePopups, targets.HmiDevice.Name, actions, warnings);
                    _hmiExecutor.Apply(project, targets.Hmi, plan.HmiPlan, syntheticPlan, libraries: null, warnings: warnings);
                    actions.Add(TextFormat.Format(OpennessText.Apply_HmiChanged, targets.HmiDevice.Name));
                }

                TimeLimitedOperation.ThrowIfExpired(token, OpennessText.Apply_PhaseCommit, OpennessText.Apply_ChangesRolledBack);
                tx.CommitOnDispose();
            }
        }

        private static void DeleteBlocks(Targets targets, List<string> names, List<string> actions, List<DiagnosticIssue> warnings)
        {
            foreach (string name in names)
            {
                PlcBlock existing = PlcObjectFinder.FindBlock(targets.Plc.BlockGroup, name);
                if (existing != null)
                {
                    existing.Delete();
                    actions.Add(TextFormat.Format(OpennessText.Apply_BlockDeleted, name, targets.PlcDevice.Name));
                    continue;
                }

                warnings.Add(new DiagnosticIssue
                {
                    Code = "APPLY_DELETE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Warning,
                    Message = TextFormat.Format(OpennessText.Apply_BlockToDeleteNotFound, name, targets.PlcDevice.Name)
                });
            }
        }

        // [WARNINGS AND CONSEQUENCES] The import cannot carry the timing of cyclic OBs, and setting it must stay outside the transaction.
        private void ApplyCyclicTimings(Project project, ResolvedApplyPlan plan, Targets targets, ToolResult result)
        {
            if (targets.PlcDevice == null) return;

            Device device = DeviceFinder.Find(project, targets.PlcDevice.Name);
            PlcSoftware plc = device == null ? null : _plcExecutor.FindPlcSoftware(device);
            if (plc == null) return;

            var timings = new List<CyclicTimingReading>();
            result.Diagnostics.AddRange(_plcExecutor.ApplyCyclicTimings(plc, plan.PlcPlan, timings));
            if (timings.Count > 0) result.Data["cyclicTimings"] = timings;
        }

        /// <summary>The generators need the languages of the target project, which a patch does not contain.</summary>
        private static ExecutionPlan SyntheticPlanFor(Project project, ApplyRequest request)
        {
            List<string> languages = project.LanguageSettings.ActiveLanguages
                .Cast<Language>()
                .Select(l => l?.Culture?.Name)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();
            if (languages.Count == 0) languages.Add("en-US");

            return new ExecutionPlan
            {
                TiaMajorVersion = request.TiaMajorVersion,
                ProjectName = project.Name,
                Manifest = new ProjectManifest
                {
                    Project = new ProjectOptions
                    {
                        Name = project.Name,
                        Languages = new LanguageOptions { Active = languages }
                    }
                }
            };
        }

        private sealed class Targets
        {
            public Device PlcDevice { get; set; }
            public PlcSoftware Plc { get; set; }
            public Device HmiDevice { get; set; }
            public object Hmi { get; set; }

            public List<string> DeviceNames() => new[] { PlcDevice?.Name, HmiDevice?.Name }
                .Where(name => name != null)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
