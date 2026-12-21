using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Inspection
{
    public sealed class ProjectInspector
    {
        public ToolResult Inspect(string projectPath, bool attachRunning)
        {
            var result = new ToolResult { Command = "inspect", Ok = false };
            string absPath = Path.GetFullPath(projectPath);
            if (!File.Exists(absPath))
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"TIA project file not found: '{absPath}'. (If the path contains spaces, wrap it in quotes.)",
                    Path = absPath
                });
                result.ExitCode = 1;
                return result;
            }

            using (var session = attachRunning ? TiaSession.AttachFirstRunning() : TiaSession.StartNew(false))
            {
                Project project = null;
                try
                {
                    project = session.Portal.Projects.OpenWithUpgrade(new FileInfo(absPath));
                    TopologySnapshot snap = ProjectTopologyService.AnalyzeProject(project, TopologyDepth.Summary);
                    var devicesList = new List<Dictionary<string, object>>();

                    foreach (var disc in snap.Devices)
                    {
                        var devObj = new Dictionary<string, object>
                        {
                            ["name"] = disc.Device.Name,
                            ["group"] = disc.GroupPath,
                            ["role"] = disc.Info.Role,
                            ["ip"] = disc.Info.Ip,
                            ["typeIdentifier"] = disc.Device.TypeIdentifier,
                            ["items"] = InspectItems(disc.Device)
                        };
                        devicesList.Add(devObj);
                    }

                    result.Data["projectName"] = project.Name;
                    result.Data["path"] = project.Path.FullName;
                    result.Data["devices"] = devicesList;
                    result.Ok = true;
                    result.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, absPath));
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

        public ToolResult Verify(string projectPath, bool attachRunning)
        {
            var result = new ToolResult { Command = "verify", Ok = false };
            string absPath = Path.GetFullPath(projectPath);
            if (!File.Exists(absPath))
            {
                result.Diagnostics.Add(new DiagnosticIssue
                {
                    Code = "FILE_NOT_FOUND",
                    Severity = DiagnosticSeverity.Error,
                    Message = $"TIA project file not found: '{absPath}'. (If the path contains spaces, wrap it in quotes.)",
                    Path = absPath
                });
                result.ExitCode = 1;
                return result;
            }

            using (var session = attachRunning ? TiaSession.AttachFirstRunning() : TiaSession.StartNew(false))
            {
                Project project = null;
                try
                {
                    project = session.Portal.Projects.OpenWithUpgrade(new FileInfo(absPath));
                    var merged = new CompilerSummary { State = "Success" };

                    foreach (var disc in ProjectTopologyService.EnumerateAllDevices(project))
                    {
                        CompilerSummary part = ProjectCompiler.Compile(disc.Device);
                        if (part == null) continue;
                        merged.ErrorCount += part.ErrorCount;
                        merged.WarningCount += part.WarningCount;
                        merged.Messages.AddRange(part.Messages);
                        if (part.ErrorCount > 0) merged.State = "Error";
                        else if (part.WarningCount > 0 && merged.State != "Error") merged.State = "Warning";
                    }

                    result.Compiler = merged;
                    result.Ok = merged.ErrorCount == 0;
                    result.ExitCode = result.Ok ? 0 : 2;
                }
                catch (Exception ex)
                {
                    result.Diagnostics.Add(OpennessExceptionMapper.Map(ex, absPath));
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

        private static List<Dictionary<string, object>> InspectItems(Device device)
        {
            var list = new List<Dictionary<string, object>>();
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                var entry = new Dictionary<string, object>
                {
                    ["name"] = item.Name,
                    ["positionNumber"] = item.PositionNumber,
                    ["typeIdentifier"] = item.TypeIdentifier,
                    ["isPlugged"] = item.IsPlugged
                };

                if (item.Addresses != null && item.Addresses.Count > 0)
                {
                    var addrs = new List<Dictionary<string, object>>();
                    foreach (Address addr in item.Addresses)
                    {
                        addrs.Add(new Dictionary<string, object>
                        {
                            ["ioType"] = addr.IoType.ToString(),
                            ["startAddress"] = addr.StartAddress,
                            ["lengthBits"] = addr.Length
                        });
                    }
                    entry["addresses"] = addrs;
                }

                SoftwareContainer sc = item.GetService<SoftwareContainer>();
                if (sc?.Software is PlcSoftware plc)
                {
                    entry["plcSoftware"] = new Dictionary<string, object>
                    {
                        ["blocks"] = CollectBlockNames(plc.BlockGroup),
                        ["types"] = CollectTypeNames(plc.TypeGroup),
                        ["tagTables"] = CollectTagTables(plc.TagTableGroup)
                    };
                }

                list.Add(entry);
            }
            return list;
        }

        private static List<string> CollectBlockNames(PlcBlockGroup group, string prefix = "")
        {
            var names = new List<string>();
            foreach (PlcBlock b in group.Blocks)
                names.Add($"{prefix}{b.Name} ({b.ProgrammingLanguage}, #{b.Number})");
            foreach (PlcBlockUserGroup sub in group.Groups)
                names.AddRange(CollectBlockNames(sub, prefix + sub.Name + "/"));
            return names;
        }

        private static List<string> CollectTypeNames(PlcTypeGroup group, string prefix = "")
        {
            var names = new List<string>();
            foreach (PlcType t in group.Types)
                names.Add(prefix + t.Name);
            foreach (PlcTypeUserGroup sub in group.Groups)
                names.AddRange(CollectTypeNames(sub, prefix + sub.Name + "/"));
            return names;
        }

        private static List<string> CollectTagTables(PlcTagTableGroup group, string prefix = "")
        {
            var names = new List<string>();
            foreach (PlcTagTable t in group.TagTables)
                names.Add($"{prefix}{t.Name} ({t.Tags.Count} tags)");
            foreach (PlcTagTableUserGroup sub in group.Groups)
                names.AddRange(CollectTagTables(sub, prefix + sub.Name + "/"));
            return names;
        }
    }
}
