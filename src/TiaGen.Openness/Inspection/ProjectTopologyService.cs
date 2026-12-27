using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.MC.Drives;
using Siemens.Engineering.SW;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Session;

namespace TiaGen.Openness.Inspection
{
    public sealed class ProjectTopologyService
    {
        public ToolResult GetTopology(string projectPath, TopologyDepth depth, bool attachRunning)
        {
            return ProjectOperation.Run("topology", projectPath, attachRunning, (session, handle, result) =>
                result.Data["topology"] = AnalyzeProject(handle.Project, depth).Report);
        }

        public static List<DiscoveredDevice> EnumerateAllDevices(Project project)
        {
            var list = new List<DiscoveredDevice>();
            if (project == null) return list;

            // 1. Root-level devices
            foreach (Device dev in project.Devices)
            {
                list.Add(new DiscoveredDevice { Device = dev, GroupPath = string.Empty });
            }

            // 2. Devices nested inside DeviceGroups folders
            foreach (DeviceUserGroup grp in project.DeviceGroups)
            {
                CollectDeviceGroupRecursive(grp, grp.Name, list);
            }

            // 3. Ungrouped devices group (e.g. unlinked IO devices or drives)
            object ungrouped = project.GetType().GetProperty("UngroupedDevicesGroup")?.GetValue(project, null);
            if (ungrouped != null)
            {
                var devicesProp = ungrouped.GetType().GetProperty("Devices")?.GetValue(ungrouped, null) as IEnumerable;
                if (devicesProp != null)
                {
                    foreach (object obj in devicesProp)
                    {
                        if (obj is Device dev)
                            list.Add(new DiscoveredDevice { Device = dev, GroupPath = "(Ungrouped)" });
                    }
                }
            }

            return list;
        }

        private static void CollectDeviceGroupRecursive(DeviceUserGroup group, string path, List<DiscoveredDevice> target)
        {
            foreach (Device dev in group.Devices)
            {
                target.Add(new DiscoveredDevice { Device = dev, GroupPath = path });
            }

            foreach (DeviceUserGroup sub in group.Groups)
            {
                CollectDeviceGroupRecursive(sub, $"{path}/{sub.Name}", target);
            }
        }

        public static TopologySnapshot AnalyzeProject(Project project, TopologyDepth depth)
        {
            var report = new ProjectTopologyReport
            {
                ProjectName = project.Name,
                ProjectPath = project.Path?.FullName,
                Depth = depth
            };

            // Subnets & IoSystems map
            var ioSystemMap = new Dictionary<string, IoSystemTopologyInfo>(StringComparer.OrdinalIgnoreCase);
            NetworkTopologyReader.ReadSubnets(project, report, ioSystemMap);

            var discovered = EnumerateAllDevices(project);

            // First pass: inspect devices, network interfaces, IO controllers/connectors & role classification
            foreach (var disc in discovered)
            {
                Device dev = disc.Device;
                var info = new DeviceTopologyInfo
                {
                    Name = dev.Name,
                    Group = disc.GroupPath,
                    TypeIdentifier = dev.TypeIdentifier
                };

                bool hasIoConnector = false;
                bool hasDriveObject = false;
                var driveObjectNames = new List<string>();
                var telegramSummaries = new List<string>();
                int pluggedModules = 0;

                var parentMap = DeviceInspector.BuildDeviceItemParentMap(dev);

                foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(dev))
                {
                    if (!string.IsNullOrWhiteSpace(item.TypeIdentifier) && item.PositionNumber > 0)
                        pluggedModules++;

                    // [ERROR HANDLING AND EDGE CASES] Collect IO addresses (resolve outer rack module slot when Addresses live on submodule position 1)
                    if (item.Addresses != null && item.Addresses.Count > 0)
                    {
                        DeviceInspector.ResolveRackModuleAndSlot(item, parentMap, out string modName, out int rackSlot);
                        foreach (Address addr in item.Addresses)
                        {
                            info.IoAddresses.Add(new IoAddressInfo
                            {
                                ModuleName = modName,
                                Slot = rackSlot,
                                IoType = addr.IoType.ToString(),
                                StartAddress = addr.StartAddress,
                                LengthBits = addr.Length
                            });
                        }
                    }

                    // Network interface: IP, Subnet, IoController, IoConnector
                    NetworkInterface netIf = item.GetService<NetworkInterface>();
                    if (netIf != null)
                    {
                        NetworkTopologyReader.ReadInterface(netIf, dev, info, ioSystemMap, ref hasIoConnector);
                    }

                    // Software containers (PLC / HMI)
                    SoftwareContainer sc = item.GetService<SoftwareContainer>();
                    if (sc?.Software is PlcSoftware plcSw)
                    {
                        disc.PlcSoftware = plcSw;
                    }
                    else if (sc?.Software != null)
                    {
                        string swType = sc.Software.GetType().Name;
                        if (swType.IndexOf("Hmi", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            disc.HmiSoftware = sc.Software;
                        }
                    }

                    // Optional Startdrive DriveObjectContainer detection via reflection
                    DriveTopologyReader.TryDetectDriveObjects(item, disc, ref hasDriveObject, driveObjectNames, telegramSummaries);
                }

                info.ModulesCount = pluggedModules;
                info.Role = DeviceInspector.ClassifyDeviceRole(dev, disc.PlcSoftware, disc.HmiSoftware, hasDriveObject, hasIoConnector);

                if (disc.PlcSoftware != null)
                {
                    info.Plc = PlcTopologyReader.BuildPlcTopology(disc.PlcSoftware, depth);
                }
                else if (disc.HmiSoftware != null)
                {
                    info.Hmi = HmiTopologyReader.BuildHmiTopology(disc.HmiSoftware, depth);
                }
                else if (info.Role == "VFD")
                {
                    info.Vfd = new VfdTopologySummary
                    {
                        DriveObjectsCount = driveObjectNames.Count,
                        TelegramsCount = telegramSummaries.Count,
                        DriveObjects = driveObjectNames,
                        Telegrams = telegramSummaries
                    };
                }

                disc.Info = info;
                report.Devices.Add(info);
            }

            // Second pass: resolve IoController name onto every IO-Device
            foreach (var info in report.Devices)
            {
                if (!string.IsNullOrEmpty(info.IoSystem) &&
                    ioSystemMap.TryGetValue(info.IoSystem, out IoSystemTopologyInfo ioSys) &&
                    !string.Equals(ioSys.ControllerDevice, info.Name, StringComparison.OrdinalIgnoreCase))
                {
                    info.IoController = ioSys.ControllerDevice;
                }
            }

            report.IoSystems = ioSystemMap.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();

            return new TopologySnapshot
            {
                Report = report,
                Devices = discovered
            };
        }

        public static string ResolveDriveObjectName(DriveObject drv, string fallbackOwnerName, int index)
        {
            return DriveTopologyReader.ResolveDriveObjectName(drv, fallbackOwnerName, index);
        }

        public static List<string> EnumerateTechnologyObjectNames(PlcSoftware plc)
        {
            return PlcTopologyReader.EnumerateTechnologyObjectNames(plc);
        }

        public static string TryGetAttributeString(IEngineeringObject obj, string attributeName)
        {
            if (obj == null) return null;
            try
            {
                object val = obj.GetAttribute(attributeName);
                return val?.ToString();
            }
            catch
            {
                return null;
            }
        }
    }
}
