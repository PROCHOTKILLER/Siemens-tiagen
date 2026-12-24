using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using System.Reflection;
using System.Threading;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Apply;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Executors
{
    /// <summary>
    /// Applies incremental changes (blocks, LAD JSON, tags, DB start values, TOs, HMI artifacts)
    /// to an existing TIA Portal project with automatic .zap17 backup, Safety/Know-How protection guards,
    /// atomic transaction, and selective post-apply compilation.
    /// </summary>
    public sealed class ApplyOrchestrator
    {
        public ToolResult ExecuteApply(ApplyRequest request, ResolvedApplyPlan plan)
        {
            if (request.TimeoutSeconds.HasValue && request.TimeoutSeconds.Value > 0)
            {
                return RunWithStaTimeout(() => ExecuteApplyCore(request, plan), request.TimeoutSeconds.Value);
            }
            return ExecuteApplyCore(request, plan);
        }

        private static ToolResult RunWithStaTimeout(Func<ToolResult> work, int timeoutSeconds)
        {
            ToolResult threadResult = null;
            Exception threadEx = null;

            var thread = new Thread(() =>
            {
                try { threadResult = work(); }
                catch (Exception ex) { threadEx = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();

            if (!thread.Join(TimeSpan.FromSeconds(timeoutSeconds)))
            {
                var timeoutRes = new ToolResult { Command = "apply", Ok = false, ExitCode = 1 };
                timeoutRes.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "TIA_TIMEOUT",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"Operation exceeded timeout of {timeoutSeconds}s while executing against TIA Portal.",
                    Path = "apply"
                });
                return timeoutRes;
            }

            if (threadEx != null)
            {
                var errRes = new ToolResult { Command = "apply", Ok = false, ExitCode = 1 };
                errRes.Diagnostics.Add(OpennessExceptionMapper.Map(threadEx, "apply"));
                return errRes;
            }

            return threadResult ?? new ToolResult { Command = "apply", Ok = false, ExitCode = 1 };
        }

        private ToolResult ExecuteApplyCore(ApplyRequest request, ResolvedApplyPlan plan)
        {
            var result = new ToolResult { Command = "apply", Ok = false };
            var appliedActions = new List<string>();

            using (var session = request.AttachRunning
                ? TiaSession.AttachFirstRunning(disableGlobalSearch: true)
                : TiaSession.StartNew(request.ForceUi, disableGlobalSearch: true))
            {
                Project project = null;
                try
                {
                    project = OpenTargetProject(session.Portal, plan.ProjectPathAbsolute, request.AttachRunning);

                    // PHASE 1: Automatic .zap17 backup BEFORE any project mutation (outside Transaction)
                    if (request.BackupEnabled)
                    {
                        string backupFile = CreateBackupArchive(project, request.BackupPath, request.TiaMajorVersion);
                        result.Data["backupPath"] = backupFile;
                        result.Artifacts.Add(backupFile);
                        appliedActions.Add($"Created backup archive: {Path.GetFileName(backupFile)}");
                    }

                    // Resolve active project languages so LAD & HMI XML generators match the target project
                    var activeLangs = new List<string>();
                    foreach (Language l in project.LanguageSettings.ActiveLanguages)
                    {
                        if (l?.Culture != null && !string.IsNullOrWhiteSpace(l.Culture.Name))
                            activeLangs.Add(l.Culture.Name);
                    }
                    if (activeLangs.Count == 0) activeLangs.Add("en-US");

                    var syntheticPlan = new ExecutionPlan
                    {
                        TiaMajorVersion = request.TiaMajorVersion,
                        ProjectName = project.Name,
                        Manifest = new ProjectManifest
                        {
                            Project = new ProjectOptions
                            {
                                Name = project.Name,
                                Languages = new LanguageOptions { Active = activeLangs }
                            }
                        }
                    };

                    var plcExec = new PlcSoftwareExecutor();
                    var hmiExec = new HmiSoftwareExecutor();
                    var compileTargets = new List<string>();

                    // Resolve target devices BEFORE opening transaction so errors fail fast
                    Device plcDevice = null;
                    PlcSoftware plcSoftware = null;
                    if (plan.HasPlcChanges)
                    {
                        plcDevice = ResolveTargetPlcDevice(project, plcExec, plan.PlcPlan?.TargetDevice ?? plan.TargetDevice);
                        plcSoftware = plcExec.FindPlcSoftware(plcDevice)
                            ?? throw new InvalidOperationException($"Device '{plcDevice.Name}' has no PlcSoftware container.");

                        // Pre-flight Safety (F_*) & Know-How Protection guard
                        EnforceBlockProtectionGuards(plcSoftware, plan.AffectedBlockNames, plan.AffectedTypeNames, request.AllowProtected, request.AllowSafety);
                    }

                    Device hmiDevice = null;
                    object hmiSoftware = null;
                    if (plan.HasHmiChanges)
                    {
                        hmiDevice = ResolveTargetHmiDevice(project, hmiExec, plan.HmiPlan?.TargetDevice ?? plan.TargetDevice);
                        hmiSoftware = hmiExec.FindHmiSoftware(hmiDevice)
                            ?? throw new InvalidOperationException($"Device '{hmiDevice.Name}' has no HMI software container.");
                    }

                    // PHASE 2: Atomic incremental mutations inside ExclusiveAccess + Transaction
                    using (ExclusiveAccess access = session.Portal.ExclusiveAccess("TiaGen Apply: " + project.Name))
                    {
                        using (Transaction tx = access.Transaction(project, "TiaGen Incremental Apply"))
                        {
                            if (plan.HasPlcChanges && plcSoftware != null)
                            {
                                foreach (string blockName in plan.DeleteBlocks)
                                {
                                    PlcBlock existing = FindBlockRecursive(plcSoftware.BlockGroup, blockName);
                                    if (existing != null)
                                    {
                                        existing.Delete();
                                        appliedActions.Add($"Deleted block '{blockName}' on '{plcDevice.Name}'");
                                    }
                                    else
                                    {
                                        appliedActions.Add($"Delete skipped: block '{blockName}' not found on '{plcDevice.Name}'");
                                    }
                                }

                                plcExec.Apply(project, plcSoftware, plan.PlcPlan, syntheticPlan, libraries: null);
                                appliedActions.Add($"Applied PLC changes to '{plcDevice.Name}'");
                                compileTargets.Add(plcDevice.Name);
                            }

                            if (plan.HasHmiChanges && hmiSoftware != null)
                            {
                                hmiExec.Apply(project, hmiSoftware, plan.HmiPlan, syntheticPlan, libraries: null);
                                appliedActions.Add($"Applied HMI changes to '{hmiDevice.Name}'");
                                if (!compileTargets.Contains(hmiDevice.Name, StringComparer.OrdinalIgnoreCase))
                                    compileTargets.Add(hmiDevice.Name);
                            }

                            tx.CommitOnDispose();
                        }
                    }

                    // Timing of cyclic OBs: the import cannot carry it (MUST stay outside Transaction)
                    if (plan.HasPlcChanges && plcDevice != null)
                    {
                        var timings = new List<CyclicTimingReading>();
                        Device timingDevice = HardwareExecutor.FindDeviceAnywhere(project, plcDevice.Name);
                        PlcSoftware timingPlc = timingDevice == null ? null : plcExec.FindPlcSoftware(timingDevice);
                        if (timingPlc != null)
                            result.Diagnostics.AddRange(plcExec.ApplyCyclicTimings(timingPlc, plan.PlcPlan, timings));
                        if (timings.Count > 0) result.Data["cyclicTimings"] = timings;
                    }

                    // PHASE 3: Selective compilation & safe save (MUST stay outside Transaction)
                    if (request.Compile)
                    {
                        foreach (string devName in compileTargets)
                        {
                            Device dev = HardwareExecutor.FindDeviceAnywhere(project, devName);
                            if (dev == null) continue;
                            CompilerSummary comp = ProjectCompiler.Compile(dev);
                            if (comp != null)
                                result.Compiler = MergeCompilerSummary(result.Compiler, comp, devName);
                        }
                    }

                    bool compileOk = result.Compiler == null || result.Compiler.ErrorCount == 0;
                    bool shouldSave = request.Save && (compileOk || request.SaveOnCompileError);

                    if (shouldSave)
                    {
                        project.Save();
                        result.Data["saved"] = true;
                        appliedActions.Add("Saved project");
                    }
                    else
                    {
                        result.Data["saved"] = false;
                        if (!request.Save)
                            appliedActions.Add("Skipped save (--no-save)");
                        else
                            appliedActions.Add("Skipped save due to compiler errors (pass --save-on-error to override)");
                    }

                    result.Ok = compileOk;
                    result.ExitCode = compileOk ? 0 : 2;
                    result.Data["projectPath"] = project.Path.FullName;
                    result.Data["targetDevices"] = compileTargets;
                    result.Data["affectedBlocks"] = plan.AffectedBlockNames;
                    result.Data["actions"] = appliedActions;
                    result.Data["notifications"] = session.Notifications;
                }
                catch (Exception ex)
                {
                    while (ex is System.Reflection.TargetInvocationException tie && tie.InnerException != null)
                        ex = tie.InnerException;
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, "apply"));
                    result.Data["notifications"] = session.Notifications;
                    result.Ok = false;
                    result.ExitCode = 1;
                }
                finally
                {
                    if (project != null && !request.AttachRunning)
                    {
                        try { project.Close(); } catch { }
                    }
                }
            }

            return result;
        }

        private static Project OpenTargetProject(TiaPortal portal, string absProjectPath, bool attachRunning)
        {
            if (attachRunning)
            {
                foreach (Project openProj in portal.Projects)
                {
                    if (string.Equals(openProj.Path.FullName, absProjectPath, StringComparison.OrdinalIgnoreCase))
                        return openProj;
                }
            }
            return portal.Projects.OpenWithUpgrade(new FileInfo(absProjectPath));
        }

        private static string CreateBackupArchive(Project project, string explicitBackupPath, int tiaMajorVersion)
        {
            string ext = $".zap{tiaMajorVersion}";
            string targetFile;

            if (!string.IsNullOrWhiteSpace(explicitBackupPath))
            {
                targetFile = Path.GetFullPath(explicitBackupPath);
                if (!targetFile.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    targetFile += ext;
            }
            else
            {
                string projParent = project.Path.Directory?.Parent?.FullName ?? project.Path.DirectoryName ?? Environment.CurrentDirectory;
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                targetFile = Path.Combine(projParent, $"{project.Name}.backup-{stamp}{ext}");
            }

            string dir = Path.GetDirectoryName(targetFile);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(targetFile)) File.Delete(targetFile);

            project.Archive(new DirectoryInfo(dir), Path.GetFileName(targetFile), ProjectArchivationMode.DiscardRestorableDataAndCompressed);
            return targetFile;
        }

        private static void EnforceBlockProtectionGuards(
            PlcSoftware plc,
            List<string> affectedBlockNames,
            List<string> affectedTypeNames,
            bool allowProtected,
            bool allowSafety)
        {
            if (affectedTypeNames != null && affectedTypeNames.Count > 0 && plc.TypeGroup != null)
            {
                foreach (string typeName in affectedTypeNames)
                {
                    PlcType existingType = FindTypeRecursive(plc.TypeGroup, typeName);
                    if (existingType == null) continue;
                    PropertyInfo khpProp = existingType.GetType().GetProperty("IsKnowHowProtected");
                    bool isProtected = khpProp != null && khpProp.GetValue(existingType, null) is bool b && b;
                    if (isProtected && !allowProtected)
                    {
                        throw new InvalidOperationException(
                            $"Guard blocked modification of Know-How Protected UDT/type '{existingType.Name}'. Pass --allow-protected to override.");
                    }
                }
            }

            if (affectedBlockNames == null || affectedBlockNames.Count == 0) return;

            foreach (string name in affectedBlockNames)
            {
                PlcBlock existing = FindBlockRecursive(plc.BlockGroup, name);
                if (existing == null) continue;

                if (existing.IsKnowHowProtected && !allowProtected)
                {
                    throw new InvalidOperationException(
                        $"Guard blocked modification of Know-How Protected block '{existing.Name}'. Pass --allow-protected to override.");
                }

                string lang = existing.ProgrammingLanguage.ToString();
                if (ApplyPatchPlanner.IsSafetyProgrammingLanguage(lang) && !allowSafety)
                {
                    throw new InvalidOperationException(
                        $"Guard blocked modification of Safety block '{existing.Name}' (language: {lang}). Pass --allow-safety to override.");
                }
            }
        }

        private static Device ResolveTargetPlcDevice(Project project, PlcSoftwareExecutor plcExec, string requestedName)
        {
            if (!string.IsNullOrWhiteSpace(requestedName))
            {
                return HardwareExecutor.FindDeviceAnywhere(project, requestedName)
                    ?? throw new InvalidOperationException($"Target PLC device '{requestedName}' not found in project '{project.Name}'.");
            }

            var plcs = EnumerateAllDevices(project).Where(d => plcExec.FindPlcSoftware(d) != null).ToList();
            if (plcs.Count == 1) return plcs[0];
            if (plcs.Count == 0)
                throw new InvalidOperationException($"No PLC devices found in project '{project.Name}'.");

            throw new InvalidOperationException(
                $"Project '{project.Name}' contains multiple PLC devices ({string.Join(", ", plcs.Select(d => d.Name))}). Specify --device <name>.");
        }

        private static Device ResolveTargetHmiDevice(Project project, HmiSoftwareExecutor hmiExec, string requestedName)
        {
            if (!string.IsNullOrWhiteSpace(requestedName))
            {
                return HardwareExecutor.FindDeviceAnywhere(project, requestedName)
                    ?? throw new InvalidOperationException($"Target HMI device '{requestedName}' not found in project '{project.Name}'.");
            }

            var hmis = EnumerateAllDevices(project).Where(d => hmiExec.FindHmiSoftware(d) != null).ToList();
            if (hmis.Count == 1) return hmis[0];
            if (hmis.Count == 0)
                throw new InvalidOperationException($"No HMI devices found in project '{project.Name}'.");

            throw new InvalidOperationException(
                $"Project '{project.Name}' contains multiple HMI devices ({string.Join(", ", hmis.Select(d => d.Name))}). Specify --device <name>.");
        }

        private static List<Device> EnumerateAllDevices(Project project)
        {
            var list = new List<Device>();
            foreach (Device d in project.Devices) list.Add(d);
            foreach (DeviceUserGroup g in project.DeviceGroups) CollectGroupDevices(g, list);
            return list;
        }

        private static void CollectGroupDevices(DeviceUserGroup group, List<Device> list)
        {
            foreach (Device d in group.Devices) list.Add(d);
            foreach (DeviceUserGroup sub in group.Groups) CollectGroupDevices(sub, list);
        }


        private static PlcType FindTypeRecursive(PlcTypeGroup group, string name)
        {
            PlcType found = group.Types.Find(name);
            if (found != null) return found;
            foreach (PlcTypeUserGroup sub in group.Groups)
            {
                found = FindTypeRecursive(sub, name);
                if (found != null) return found;
            }
            return null;
        }

        private static PlcBlock FindBlockRecursive(PlcBlockGroup group, string name)
        {
            PlcBlock found = group.Blocks.Find(name);
            if (found != null) return found;
            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                found = FindBlockRecursive(sub, name);
                if (found != null) return found;
            }
            return null;
        }

        private static CompilerSummary MergeCompilerSummary(CompilerSummary target, CompilerSummary part, string deviceName)
        {
            if (part == null) return target;
            if (target == null) target = new CompilerSummary { State = "Success" };

            target.ErrorCount += part.ErrorCount;
            target.WarningCount += part.WarningCount;

            foreach (var msg in part.Messages)
            {
                msg.Path = string.IsNullOrWhiteSpace(msg.Path) ? deviceName : $"{deviceName}/{msg.Path}";
                target.Messages.Add(msg);
            }

            if (part.ErrorCount > 0)
                target.State = "Error";
            else if (part.WarningCount > 0 && target.State != "Error")
                target.State = "Warning";

            return target;
        }
    }
}
