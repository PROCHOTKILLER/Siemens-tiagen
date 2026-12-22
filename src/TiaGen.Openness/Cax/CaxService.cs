using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Siemens.Engineering;
using Siemens.Engineering.Cax;
using Siemens.Engineering.HW;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Cax
{
    public sealed class CaxOperationSummary
    {
        public string Operation { get; set; } // Export | Import
        public bool Succeeded { get; set; }
        public bool PartialSuccess { get; set; }
        public string AmlFile { get; set; }
        public string LogFile { get; set; }
        public string Device { get; set; }
        public string ImportOption { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
        public List<string> LogLines { get; set; } = new List<string>();
    }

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

            if (Enum.TryParse(optionName.Trim(), ignoreCase: true, out CaxImportOptions parsed))
                return parsed;

            throw new ArgumentException(
                $"Invalid CAx import option '{optionName}'. Allowed: OverwriteTiaDevice, RetainTiaDevice, MoveToParkingLot.");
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
                throw new FileNotFoundException($"CAx/AML file not found: '{absAml}'.", absAml);

            CaxProvider provider = project.GetService<CaxProvider>()
                ?? throw new NotSupportedException("CaxProvider service is not available on this TIA Portal project.");

            CaxImportOptions opt = ParseImportOptions(importOptionName);
            string absLog = !string.IsNullOrWhiteSpace(logFilePath)
                ? Path.GetFullPath(logFilePath)
                : Path.Combine(
                    Path.GetDirectoryName(absAml) ?? Path.GetTempPath(),
                    Path.GetFileNameWithoutExtension(absAml) + ".import.log");

            Directory.CreateDirectory(Path.GetDirectoryName(absLog));
            if (File.Exists(absLog)) File.Delete(absLog);

            bool ok = provider.Import(new FileInfo(absAml), new FileInfo(absLog), opt);
            ParseLog(absLog, out var errors, out var warnings, out var logLines);

            return new CaxOperationSummary
            {
                Operation = "Import",
                Succeeded = ok,
                PartialSuccess = false,
                AmlFile = absAml,
                LogFile = absLog,
                ImportOption = opt.ToString(),
                Errors = errors,
                Warnings = warnings,
                LogLines = logLines
            };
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

            CaxProvider provider = project.GetService<CaxProvider>()
                ?? throw new NotSupportedException("CaxProvider service is not available on this TIA Portal project.");

            string absLog = !string.IsNullOrWhiteSpace(logFilePath)
                ? Path.GetFullPath(logFilePath)
                : Path.Combine(
                    Path.GetDirectoryName(absAml),
                    Path.GetFileNameWithoutExtension(absAml) + ".export.log");

            Directory.CreateDirectory(Path.GetDirectoryName(absLog));
            if (File.Exists(absAml)) File.Delete(absAml);
            if (File.Exists(absLog)) File.Delete(absLog);

            bool ok;
            string exportedDeviceName = null;

            if (!string.IsNullOrWhiteSpace(deviceName))
            {
                Device target = FindDeviceAnywhere(project, deviceName)
                    ?? throw new InvalidOperationException($"Device '{deviceName}' not found in project '{project.Name}'.");
                exportedDeviceName = target.Name;
                ok = provider.Export(target, new FileInfo(absAml), new FileInfo(absLog));
            }
            else
            {
                ok = provider.Export(project, new FileInfo(absAml), new FileInfo(absLog));
            }

            ParseLog(absLog, out var errors, out var warnings, out var logLines);

            // TIA Portal CAx skips unsupported devices (e.g. Comfort HMI panels) and returns false
            // even when a valid non-empty .aml file was generated for the PLC/IO/VFD hardware.
            bool amlWritten = File.Exists(absAml) && new FileInfo(absAml).Length > 0;
            bool partial = !ok && amlWritten;

            return new CaxOperationSummary
            {
                Operation = "Export",
                Succeeded = ok,
                PartialSuccess = partial,
                AmlFile = absAml,
                LogFile = absLog,
                Device = exportedDeviceName,
                Errors = errors,
                Warnings = warnings,
                LogLines = logLines
            };
        }

        public static ToolResult ExportStandalone(string projectPath, string amlOutPath, string deviceName, bool attachRunning)
        {
            var result = new ToolResult { Command = "cax export", Ok = false };
            string absProject = Path.GetFullPath(projectPath);
            if (!File.Exists(absProject))
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"TIA project file not found: '{absProject}'.",
                    Path = absProject
                });
                result.ExitCode = 1;
                return result;
            }

            using (var session = attachRunning ? TiaSession.AttachFirstRunning() : TiaSession.StartNew(false))
            {
                Project project = null;
                try
                {
                    project = session.Portal.Projects.OpenWithUpgrade(new FileInfo(absProject));
                    CaxOperationSummary summary = ExportProject(project, amlOutPath, deviceName);

                    result.Data["cax"] = summary;
                    if (File.Exists(summary.AmlFile)) result.Artifacts.Add(summary.AmlFile);
                    if (File.Exists(summary.LogFile)) result.Artifacts.Add(summary.LogFile);

                    if (summary.Succeeded)
                    {
                        result.Ok = true;
                        result.ExitCode = 0;
                    }
                    else if (summary.PartialSuccess)
                    {
                        result.Ok = true;
                        result.ExitCode = 0;
                        result.Diagnostics.Add(new DiagnosticIssue
                        {
                            Code = "CAX_PARTIAL_EXPORT",
                            Severity = DiagnosticSeverity.Warning,
                            Message = $"CAx export produced '{Path.GetFileName(summary.AmlFile)}' with {summary.Errors.Count} skipped/error item(s). See log: '{summary.LogFile}'.",
                            Path = summary.LogFile,
                            Details = summary.Errors.Count > 0 ? summary.Errors : summary.LogLines
                        });
                    }
                    else
                    {
                        result.Ok = false;
                        result.ExitCode = 1;
                        result.Diagnostics.Add(new DiagnosticIssue
                        {
                            Code = "CAX_EXPORT_FAILED",
                            Severity = DiagnosticSeverity.Error,
                            Message = $"CaxProvider.Export failed without generating an AML file. See log: '{summary.LogFile}'.",
                            Path = summary.LogFile,
                            Details = summary.Errors.Count > 0 ? summary.Errors : summary.LogLines
                        });
                    }
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, absProject));
                    result.Ok = false;
                    result.ExitCode = 1;
                }
                finally
                {
                    if (project != null) { try { project.Close(); } catch { } }
                }
            }

            return result;
        }

        public static ToolResult ImportStandalone(
            string projectPath,
            string amlInPath,
            string importOptionName,
            bool saveProject,
            bool attachRunning)
        {
            var result = new ToolResult { Command = "cax import", Ok = false };
            string absProject = Path.GetFullPath(projectPath);
            if (!File.Exists(absProject))
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"TIA project file not found: '{absProject}'.",
                    Path = absProject
                });
                result.ExitCode = 1;
                return result;
            }

            using (var session = attachRunning ? TiaSession.AttachFirstRunning() : TiaSession.StartNew(false))
            {
                Project project = null;
                try
                {
                    project = session.Portal.Projects.OpenWithUpgrade(new FileInfo(absProject));
                    CaxOperationSummary summary = ImportIntoProject(project, amlInPath, importOptionName);

                    if (summary.Succeeded && saveProject)
                    {
                        project.Save();
                    }

                    result.Data["cax"] = summary;
                    result.Data["saved"] = summary.Succeeded && saveProject;
                    if (File.Exists(summary.LogFile)) result.Artifacts.Add(summary.LogFile);
                    if (summary.Succeeded && saveProject) result.Artifacts.Add(absProject);

                    result.Ok = summary.Succeeded;
                    result.ExitCode = summary.Succeeded ? 0 : 1;
                    if (!summary.Succeeded)
                    {
                        result.Diagnostics.Add(new DiagnosticIssue
                        {
                            Code = "CAX_IMPORT_FAILED",
                            Severity = DiagnosticSeverity.Error,
                            Message = $"CaxProvider.Import returned false. See log: '{summary.LogFile}'.",
                            Path = summary.LogFile,
                            Details = summary.Errors.Count > 0 ? summary.Errors : summary.LogLines
                        });
                    }
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, absProject));
                    result.Ok = false;
                    result.ExitCode = 1;
                }
                finally
                {
                    if (project != null) { try { project.Close(); } catch { } }
                }
            }

            return result;
        }

        private static Device FindDeviceAnywhere(Project project, string deviceName)
        {
            Device direct = project.Devices.Find(deviceName);
            if (direct != null) return direct;

            var all = ProjectTopologyService.EnumerateAllDevices(project);
            return all.FirstOrDefault(d => string.Equals(d.Device.Name, deviceName, StringComparison.OrdinalIgnoreCase))?.Device;
        }

        private static void ParseLog(
            string logPath,
            out List<string> errors,
            out List<string> warnings,
            out List<string> summaryLines)
        {
            errors = new List<string>();
            warnings = new List<string>();
            summaryLines = new List<string>();

            if (string.IsNullOrWhiteSpace(logPath) || !File.Exists(logPath))
                return;

            try
            {
                var nonDebug = new List<string>();
                foreach (string raw in File.ReadAllLines(logPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (string.IsNullOrEmpty(line)) continue;

                    if (line.IndexOf(": DEBUG:", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    nonDebug.Add(line);

                    if (line.IndexOf(": ERROR:", StringComparison.OrdinalIgnoreCase) >= 0)
                        errors.Add(line);
                    else if (line.IndexOf(": WARN", StringComparison.OrdinalIgnoreCase) >= 0)
                        warnings.Add(line);
                }

                // Keep up to 50 non-debug lines, prioritizing the tail (where errors and final completion counts live)
                if (nonDebug.Count <= 50)
                {
                    summaryLines = nonDebug;
                }
                else
                {
                    summaryLines.AddRange(nonDebug.Skip(nonDebug.Count - 50));
                }
            }
            catch
            {
                // Ignore unreadable log errors
            }
        }
    }
}
