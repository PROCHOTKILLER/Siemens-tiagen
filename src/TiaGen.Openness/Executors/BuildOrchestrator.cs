using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Cax;
using TiaGen.Openness.Libraries;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Executors
{
    public sealed class BuildOrchestrator
    {
        public ToolResult ExecuteBuild(ExecutionPlan plan, bool forceUi, bool attachRunning)
        {
            var result = new ToolResult { Command = "build", Ok = false };
            var manifest = plan.Manifest;
            bool withUi = forceUi || string.Equals(manifest.Tia.Mode, "WithUserInterface", StringComparison.OrdinalIgnoreCase);

            // PHASE 1: Session, Project, GlobalLibraries & optional CAx/AML import (MUST stay outside Transaction)
            using (var session = attachRunning
                ? TiaSession.AttachFirstRunning(manifest.Tia.DisableGlobalSearch)
                : TiaSession.StartNew(withUi, manifest.Tia.DisableGlobalSearch))
            {
                Project project = null;
                GlobalLibraryRegistry libraries = null;
                try
                {
                    project = OpenOrCreateProject(session.Portal, plan);
                    ConfigureLanguagesAndProjectOptions(project, plan);

                    // Optional CAx / AutomationML (.aml) hardware import (runs outside ExclusiveAccess/Transaction)
                    if (!string.IsNullOrWhiteSpace(plan.AmlImportFileAbsolute))
                    {
                        string amlLogPath = Path.Combine(plan.TargetDirectoryAbsolute, $"{plan.ProjectName}.cax-import.log");
                        CaxOperationSummary caxSum = CaxService.ImportIntoProject(
                            project,
                            plan.AmlImportFileAbsolute,
                            manifest.Hardware?.AmlImportOptions,
                            amlLogPath);

                        result.Data["caxImport"] = caxSum;
                        if (File.Exists(caxSum.LogFile))
                            result.Artifacts.Add(caxSum.LogFile);

                        if (!caxSum.Succeeded)
                        {
                            throw new InvalidOperationException(
                                $"CAx/AML import of '{plan.AmlImportFileAbsolute}' failed. See log: '{caxSum.LogFile}'.");
                        }
                    }

                    libraries = new GlobalLibraryRegistry(project);
                    libraries.OpenGlobalLibraries(session.Portal, plan.ResolvedLibraries);

                    // PHASE 2: Atomic project mutations inside ExclusiveAccess + Transaction
                    Dictionary<string, Device> devices;
                    using (ExclusiveAccess access = session.Portal.ExclusiveAccess("TiaGen Build: " + plan.ProjectName))
                    {
                        using (Transaction tx = access.Transaction(project, "TiaGen Apply Manifest"))
                        {
                            var hwExec = new HardwareExecutor();
                            devices = hwExec.Apply(project, manifest.Hardware, libraries);

                            if (manifest.Plc != null && !string.IsNullOrWhiteSpace(manifest.Plc.TargetDevice))
                            {
                                if (!devices.TryGetValue(manifest.Plc.TargetDevice, out Device targetDev))
                                    targetDev = project.Devices.Find(manifest.Plc.TargetDevice);

                                if (targetDev == null)
                                    throw new InvalidOperationException($"Target PLC device '{manifest.Plc.TargetDevice}' not found.");

                                var plcExec = new PlcSoftwareExecutor();
                                PlcSoftware plcSoftware = plcExec.FindPlcSoftware(targetDev)
                                    ?? throw new InvalidOperationException($"Device '{targetDev.Name}' has no PlcSoftware container.");

                                plcExec.Apply(project, plcSoftware, plan, libraries);
                            }

                            tx.CommitOnDispose();
                        }
                    }

                    // PHASE 3: Compile, Save & Archive (MUST stay outside Transaction)
                    Device compileDevice = null;
                    if (!string.IsNullOrWhiteSpace(manifest.Plc?.TargetDevice))
                        compileDevice = project.Devices.Find(manifest.Plc.TargetDevice);

                    if (compileDevice != null)
                    {
                        result.Compiler = ProjectCompiler.Compile(compileDevice);
                    }

                    project.Save();
                    result.Artifacts.Add(project.Path.FullName);

                    if (manifest.Project.Archive != null && manifest.Project.Archive.Enabled)
                    {
                        string archiveName = string.IsNullOrWhiteSpace(manifest.Project.Archive.FileName)
                            ? $"{plan.ProjectName}.zap{plan.TiaMajorVersion}"
                            : manifest.Project.Archive.FileName;

                        var archMode = string.Equals(manifest.Project.Archive.Mode, "Compressed", StringComparison.OrdinalIgnoreCase)
                            ? ProjectArchivationMode.Compressed
                            : ProjectArchivationMode.DiscardRestorableDataAndCompressed;

                        var archDir = new DirectoryInfo(plan.TargetDirectoryAbsolute);
                        string archFile = Path.Combine(archDir.FullName, archiveName);
                        if (File.Exists(archFile))
                            File.Delete(archFile);
                        project.Archive(archDir, archiveName, archMode);
                        result.Artifacts.Add(archFile);
                    }

                    bool compileOk = result.Compiler == null || result.Compiler.ErrorCount == 0;
                    result.Ok = compileOk;
                    result.ExitCode = compileOk ? 0 : 2;
                    result.Data["projectPath"] = project.Path.FullName;
                    result.Data["notifications"] = session.Notifications;
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, "build"));
                    result.Ok = false;
                    result.ExitCode = 1;
                }
                finally
                {
                    // PHASE 4: Close GlobalLibraries & Project (MUST stay outside Transaction)
                    if (libraries != null)
                    {
                        try { libraries.Dispose(); } catch { }
                    }
                    if (project != null)
                    {
                        try { project.Close(); } catch { }
                    }
                }
            }

            return result;
        }

        private static Project OpenOrCreateProject(TiaPortal portal, ExecutionPlan plan)
        {
            string mode = plan.Manifest.Project.Mode ?? "CreateOrOverwrite";
            var targetDir = new DirectoryInfo(plan.TargetDirectoryAbsolute);
            if (!targetDir.Exists) targetDir.Create();

            if (string.Equals(mode, "OpenExisting", StringComparison.OrdinalIgnoreCase))
            {
                return portal.Projects.OpenWithUpgrade(new FileInfo(plan.ExpectedProjectFileAbsolute));
            }

            if (string.Equals(mode, "RetrieveTemplate", StringComparison.OrdinalIgnoreCase))
            {
                return portal.Projects.RetrieveWithUpgrade(new FileInfo(plan.TemplateArchiveAbsolute), targetDir);
            }

            string projectFolder = Path.Combine(targetDir.FullName, plan.ProjectName);
            if (Directory.Exists(projectFolder))
            {
                if (string.Equals(mode, "CreateOrOverwrite", StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(projectFolder, true);
                else
                    throw new IOException($"Project directory already exists: {projectFolder}");
            }

            return portal.Projects.Create(targetDir, plan.ProjectName);
        }

        private static void ConfigureLanguagesAndProjectOptions(Project project, ExecutionPlan plan)
        {
            var langSpec = plan.Manifest.Project.Languages;
            if (langSpec != null)
            {
                var ls = project.LanguageSettings;
                foreach (string code in langSpec.Active ?? new List<string>())
                {
                    Language lang = ls.Languages.Find(CultureInfo.GetCultureInfo(code));
                    if (lang != null && !ls.ActiveLanguages.Contains(lang))
                        ls.ActiveLanguages.Add(lang);
                }

                if (!string.IsNullOrWhiteSpace(langSpec.Editing))
                {
                    Language ed = ls.Languages.Find(CultureInfo.GetCultureInfo(langSpec.Editing));
                    if (ed != null) ls.EditingLanguage = ed;
                }

                if (!string.IsNullOrWhiteSpace(langSpec.Reference))
                {
                    Language rf = ls.Languages.Find(CultureInfo.GetCultureInfo(langSpec.Reference));
                    if (rf != null) ls.ReferenceLanguage = rf;
                }
            }

            project.IsSimulationDuringBlockCompilationEnabled = plan.Manifest.Project.SimulationSupport;
        }
    }
}
