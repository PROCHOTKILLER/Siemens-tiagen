using System;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.Cax;
using Siemens.Engineering.HW;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Cax
{
    /// <summary>
    /// Wraps Siemens.Engineering.Cax.CaxProvider for AutomationML (.aml) hardware import and export.
    /// IMPORTANT: CaxProvider operations must run OUTSIDE ExclusiveAccess / Transaction blocks.
    /// </summary>
    public static class CaxService
    {
        public static CaxImportOptions ParseImportOptions(string optionName)
        {
            if (string.IsNullOrWhiteSpace(optionName))
                return CaxImportOptions.OverwriteTiaDevice;

            // [ERROR HANDLING AND EDGE CASES] Compared by name: Enum.TryParse would also accept any number.
            foreach (CaxImportOptions option in Enum.GetValues(typeof(CaxImportOptions)))
            {
                if (string.Equals(option.ToString(), optionName.Trim(), StringComparison.OrdinalIgnoreCase))
                    return option;
            }

            throw new ToolException("CAX_IMPORT_OPTION",
                TextFormat.Format(OpennessText.Cax_InvalidImportOption, optionName, string.Join(", ", Enum.GetNames(typeof(CaxImportOptions)))));
        }

        public static CaxOperationSummary ImportIntoProject(
            Project project,
            string amlFilePath,
            string importOptionName = "OverwriteTiaDevice",
            string logFilePath = null)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            string absAml = Path.GetFullPath(amlFilePath);
            if (!File.Exists(absAml))
                throw new FileNotFoundException(TextFormat.Format(OpennessText.Cax_FileNotFound, absAml), absAml);

            CaxImportOptions option = ParseImportOptions(importOptionName);
            var summary = new CaxOperationSummary
            {
                Operation = "Import",
                AmlFile = absAml,
                LogFile = PrepareLog(logFilePath, absAml, ".import.log"),
                ImportOption = option.ToString()
            };

            summary.Succeeded = ProviderOf(project).Import(new FileInfo(absAml), new FileInfo(summary.LogFile), option);
            CaxLogReader.ReadInto(summary);
            return summary;
        }

        public static CaxOperationSummary ExportProject(
            Project project,
            string amlOutPath,
            string deviceName = null,
            string logFilePath = null)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            string absAml = Path.GetFullPath(amlOutPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absAml));

            Device device = null;
            if (!string.IsNullOrWhiteSpace(deviceName))
            {
                device = DeviceFinder.Find(project, deviceName)
                    ?? throw new ToolException("TARGET_DEVICE_NOT_FOUND", TextFormat.Format(OpennessText.Cax_DeviceNotFound, deviceName, project.Name));
            }

            var summary = new CaxOperationSummary
            {
                Operation = "Export",
                AmlFile = absAml,
                LogFile = PrepareLog(logFilePath, absAml, ".export.log"),
                Device = device?.Name
            };

            // [ERROR HANDLING AND EDGE CASES] CaxProvider does not overwrite files. An older export is kept until the new one is complete.
            string temporary = Path.Combine(Path.GetDirectoryName(absAml),
                $"{Path.GetFileNameWithoutExtension(absAml)}.{Guid.NewGuid():N}{Path.GetExtension(absAml)}");
            try
            {
                CaxProvider provider = ProviderOf(project);
                var target = new FileInfo(temporary);
                var log = new FileInfo(summary.LogFile);
                summary.Succeeded = device == null
                    ? provider.Export(project, target, log)
                    : provider.Export(device, target, log);

                // [ERROR HANDLING AND EDGE CASES] TIA Portal skips unsupported devices (e.g. Comfort panels) and returns false
                // even when it wrote a valid file for the PLC, IO and drive hardware.
                bool written = File.Exists(temporary) && new FileInfo(temporary).Length > 0;
                summary.PartialSuccess = !summary.Succeeded && written;
                if (written)
                {
                    if (File.Exists(absAml)) File.Delete(absAml);
                    File.Move(temporary, absAml);
                }
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }

            CaxLogReader.ReadInto(summary);
            return summary;
        }

        public static ToolResult ExportStandalone(string projectPath, string amlOutPath, string deviceName, bool attachRunning)
        {
            return ProjectOperation.Run("cax export", projectPath, attachRunning, (session, handle, result) =>
            {
                CaxOperationSummary summary = ExportProject(handle.Project, amlOutPath, deviceName);
                result.Data["cax"] = summary;

                bool written = summary.Succeeded || summary.PartialSuccess;
                if (written && File.Exists(summary.AmlFile)) result.Artifacts.Add(summary.AmlFile);
                if (File.Exists(summary.LogFile)) result.Artifacts.Add(summary.LogFile);

                if (summary.PartialSuccess)
                {
                    result.Diagnostics.Add(Issue("CAX_PARTIAL_EXPORT", DiagnosticSeverity.Warning,
                        TextFormat.Format(OpennessText.Cax_ExportHadErrors, Path.GetFileName(summary.AmlFile), summary.Errors.Count), summary));
                }
                else if (!summary.Succeeded)
                {
                    result.Ok = false;
                    result.ExitCode = 1;
                    result.Diagnostics.Add(Issue("CAX_EXPORT_FAILED", DiagnosticSeverity.Error,
                        OpennessText.Cax_ExportFailed, summary));
                }
            });
        }

        public static ToolResult ImportStandalone(CaxImportRequest request)
        {
            return ProjectOperation.Run("cax import", request.ProjectPath, request.AttachRunning, (session, handle, result) =>
            {
                result.Data["saved"] = false;
                handle.EnsureNoUnsavedChanges();

                // [INTENT AND RATIONALE] Wrong input must be refused before the backup is made.
                ParseImportOptions(request.ImportOption);
                string aml = Path.GetFullPath(request.AmlPath);
                if (!File.Exists(aml)) throw new FileNotFoundException(TextFormat.Format(OpennessText.Cax_FileNotFound, aml), aml);

                if (request.BackupEnabled) ProjectBackup.Create(handle.Project, request.BackupPath, result);

                CaxOperationSummary summary = ImportIntoProject(handle.Project, aml, request.ImportOption);
                result.Data["cax"] = summary;
                if (File.Exists(summary.LogFile)) result.Artifacts.Add(summary.LogFile);

                if (!summary.Succeeded)
                {
                    result.Ok = false;
                    result.ExitCode = 1;
                    result.Diagnostics.Add(Issue("CAX_IMPORT_FAILED", DiagnosticSeverity.Error,
                        OpennessText.Cax_ImportFailed +
                        (handle.OpenedHere ? "" : " " + OpennessText.Cax_ImportMayBePartial), summary));
                    return;
                }

                if (request.Save)
                {
                    handle.Project.Save();
                    result.Data["saved"] = true;
                    result.Artifacts.Add(handle.Project.Path.FullName);
                }
            });
        }

        private static CaxProvider ProviderOf(Project project)
        {
            return project.GetService<CaxProvider>()
                ?? throw new NotSupportedException(OpennessText.Cax_ProviderNotAvailable);
        }

        private static string PrepareLog(string requested, string amlFile, string suffix)
        {
            string log = string.IsNullOrWhiteSpace(requested)
                ? Path.Combine(Path.GetDirectoryName(amlFile), Path.GetFileNameWithoutExtension(amlFile) + suffix)
                : Path.GetFullPath(requested);

            Directory.CreateDirectory(Path.GetDirectoryName(log));
            if (File.Exists(log)) File.Delete(log);
            return log;
        }

        private static DiagnosticIssue Issue(string code, DiagnosticSeverity severity, string message, CaxOperationSummary summary)
        {
            return new DiagnosticIssue
            {
                Code = code,
                Severity = severity,
                Message = TextFormat.Format(OpennessText.Cax_SeeLog, message, summary.LogFile),
                Path = summary.LogFile,
                Details = summary.Errors.Count > 0 ? summary.Errors : summary.LogLines
            };
        }
    }
}
