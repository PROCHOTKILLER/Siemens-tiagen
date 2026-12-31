using System.Collections.Generic;
using System.Linq;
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
            return ProjectOperation.Run("inspect", projectPath, attachRunning, (session, handle, result) =>
            {
                TopologySnapshot snapshot = ProjectTopologyService.AnalyzeProject(handle.Project, TopologyDepth.Summary);

                result.Data["projectName"] = handle.Project.Name;
                result.Data["path"] = handle.Project.Path.FullName;
                result.Data["devices"] = snapshot.Devices.Select(found => new Dictionary<string, object>
                {
                    ["name"] = found.Device.Name,
                    ["group"] = found.GroupPath,
                    ["role"] = found.Info.Role,
                    ["ip"] = found.Info.Ip,
                    ["typeIdentifier"] = found.Device.TypeIdentifier,
                    ["items"] = InspectItems(found.Device)
                }).ToList();
                SoftwareUnitWarnings.Add(snapshot.Report.Devices, result.Diagnostics);
            });
        }

        public ToolResult Verify(string projectPath, bool attachRunning)
        {
            return ProjectOperation.Run("verify", projectPath, attachRunning, (session, handle, result) =>
            {
                result.Compiler = new CompilerSummary { State = "Success" };
                foreach (DiscoveredDevice found in ProjectTopologyService.EnumerateAllDevices(handle.Project))
                    result.Compiler = CompilerSummaryMerger.Merge(result.Compiler, ProjectCompiler.Compile(found.Device), found.Device.Name);

                result.Ok = !result.Compiler.HasErrors;
                result.ExitCode = result.Ok ? 0 : 2;
            });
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
