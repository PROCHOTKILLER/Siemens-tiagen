using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Inspection
{
    /// <summary>
    /// Exports PLC blocks (LAD, FBD, SCL, DB, OB) from an existing .ap17 project
    /// into SimaticML XML files preserving the PLC folder structure.
    /// </summary>
    public sealed class BlockExporter
    {
        public ToolResult ExportBlocks(string projectPath, string outputDir, bool attachRunning)
        {
            var result = new ToolResult { Command = "export-blocks", Ok = false };
            string absProject = Path.GetFullPath(projectPath);
            if (!File.Exists(absProject))
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"TIA project file not found: '{absProject}'. (If the path contains spaces, wrap it in quotes.)",
                    Path = absProject
                });
                result.ExitCode = 1;
                return result;
            }

            string absOut = Path.GetFullPath(outputDir);
            Directory.CreateDirectory(absOut);

            using (var session = attachRunning ? TiaSession.AttachFirstRunning() : TiaSession.StartNew(false))
            {
                Project project = null;
                try
                {
                    project = session.Portal.Projects.OpenWithUpgrade(new FileInfo(absProject));
                    var exported = new List<string>();
                    var skipped = new List<Dictionary<string, string>>();
                    var plcExec = new PlcSoftwareExecutor();

                    foreach (Device device in project.Devices)
                    {
                        PlcSoftware plc = plcExec.FindPlcSoftware(device);
                        if (plc == null) continue;

                        string devDir = Path.Combine(absOut, SanitizePathSegment(device.Name));
                        ExportGroupRecursive(plc.BlockGroup, devDir, exported, skipped);
                    }

                    result.Artifacts.AddRange(exported);
                    result.Data["projectName"] = project.Name;
                    result.Data["outputDirectory"] = absOut;
                    result.Data["exportedCount"] = exported.Count;
                    result.Data["skipped"] = skipped;
                    result.Ok = true;
                    result.ExitCode = 0;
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

        private static void ExportGroupRecursive(
            PlcBlockGroup group,
            string targetDir,
            List<string> exported,
            List<Dictionary<string, string>> skipped)
        {
            Directory.CreateDirectory(targetDir);

            foreach (PlcBlock block in group.Blocks)
            {
                string filePath = Path.Combine(targetDir, SanitizePathSegment(block.Name) + ".xml");
                try
                {
                    if (File.Exists(filePath))
                        File.Delete(filePath);

                    block.Export(new FileInfo(filePath), ExportOptions.WithDefaults);
                    exported.Add(filePath);
                }
                catch (Exception ex)
                {
                    skipped.Add(new Dictionary<string, string>
                    {
                        ["block"] = block.Name,
                        ["language"] = block.ProgrammingLanguage.ToString(),
                        ["reason"] = ex.Message
                    });
                }
            }

            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                ExportGroupRecursive(sub, Path.Combine(targetDir, SanitizePathSegment(sub.Name)), exported, skipped);
            }
        }

        private static string SanitizePathSegment(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Unnamed";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0)
                    chars[i] = '_';
            }
            return new string(chars);
        }
    }
}
