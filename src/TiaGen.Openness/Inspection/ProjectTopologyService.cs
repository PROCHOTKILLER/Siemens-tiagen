using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.MC.Drives;
using Siemens.Engineering.MC.Drives.DFI;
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
    public sealed class DiscoveredDevice
    {
        public Device Device { get; set; }
        public string GroupPath { get; set; } = string.Empty;
        public DeviceTopologyInfo Info { get; set; }
        public PlcSoftware PlcSoftware { get; set; }
        public object HmiSoftware { get; set; }
        public List<DriveObjectContainer> DriveContainers { get; set; } = new List<DriveObjectContainer>();
    }

    public sealed class TopologySnapshot
    {
        public ProjectTopologyReport Report { get; set; }
        public List<DiscoveredDevice> Devices { get; set; } = new List<DiscoveredDevice>();
    }

    public sealed class ProjectTopologyService
    {
        public ToolResult GetTopology(string projectPath, TopologyDepth depth, bool attachRunning)
        {
            var result = new ToolResult { Command = "topology", Ok = false };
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
                    TopologySnapshot snap = AnalyzeProject(project, depth);

                    result.Data["topology"] = snap.Report;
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

            foreach (Subnet subnet in project.Subnets)
            {
                var subInfo = new SubnetTopologyInfo
                {
                    Name = subnet.Name,
                    Type = TryGetAttributeString(subnet, "TypeIdentifier") ?? subnet.GetType().Name
                };

                foreach (IoSystem ioSys in subnet.IoSystems)
                {
                    subInfo.IoSystems.Add(ioSys.Name);
                    if (!ioSystemMap.ContainsKey(ioSys.Name))
                    {
                        ioSystemMap[ioSys.Name] = new IoSystemTopologyInfo
                        {
                            Name = ioSys.Name,
                            Subnet = subnet.Name
                        };
                    }
                }

                report.Subnets.Add(subInfo);
            }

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

                var parentMap = BuildDeviceItemParentMap(dev);

                foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(dev))
                {
                    if (!string.IsNullOrWhiteSpace(item.TypeIdentifier) && item.PositionNumber > 0)
                        pluggedModules++;

                    // Collect IO addresses (resolve outer rack module slot when Addresses live on submodule position 1)
                    if (item.Addresses != null && item.Addresses.Count > 0)
                    {
                        ResolveRackModuleAndSlot(item, parentMap, out string modName, out int rackSlot);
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
                        foreach (Node node in netIf.Nodes)
                        {
                            string addr = TryGetAttributeString(node, "Address");
                            string nodeType = TryGetAttributeString(node, "NodeType") ?? string.Empty;
                            bool isIpv4 = !string.IsNullOrEmpty(addr) && addr.Contains(".");
                            bool isEthernet = isIpv4 || nodeType.IndexOf("Ethernet", StringComparison.OrdinalIgnoreCase) >= 0;

                            // Prefer IPv4/Ethernet address over MPI/PROFIBUS node numbers (e.g. "1" or "2")
                            bool currentIsIpv4 = !string.IsNullOrEmpty(info.Ip) && info.Ip.Contains(".");
                            if (!string.IsNullOrEmpty(addr) && (string.IsNullOrEmpty(info.Ip) || (!currentIsIpv4 && isEthernet)))
                            {
                                info.Ip = addr;
                                string mask = TryGetAttributeString(node, "SubnetMask");
                                if (!string.IsNullOrEmpty(mask))
                                    info.SubnetMask = mask;
                                if (node.ConnectedSubnet != null)
                                    info.Subnet = node.ConnectedSubnet.Name;
                            }
                            else if (string.IsNullOrEmpty(info.Subnet) && node.ConnectedSubnet != null)
                            {
                                info.Subnet = node.ConnectedSubnet.Name;
                            }
                        }

                        if (netIf.IoControllers != null)
                        {
                            foreach (IoController ctrl in netIf.IoControllers)
                            {
                                IoSystem ioSys = ctrl.IoSystem;
                                if (ioSys != null)
                                {
                                    info.IoSystem = ioSys.Name;
                                    if (!ioSystemMap.TryGetValue(ioSys.Name, out IoSystemTopologyInfo ioInfo))
                                    {
                                        ioInfo = new IoSystemTopologyInfo { Name = ioSys.Name, Subnet = info.Subnet };
                                        ioSystemMap[ioSys.Name] = ioInfo;
                                    }
                                    ioInfo.ControllerDevice = dev.Name;
                                }
                            }
                        }

                        if (netIf.IoConnectors != null)
                        {
                            foreach (IoConnector conn in netIf.IoConnectors)
                            {
                                IoSystem connectedSys = conn.ConnectedToIoSystem;
                                if (connectedSys != null)
                                {
                                    hasIoConnector = true;
                                    info.IoSystem = connectedSys.Name;
                                    if (!ioSystemMap.TryGetValue(connectedSys.Name, out IoSystemTopologyInfo ioInfo))
                                    {
                                        ioInfo = new IoSystemTopologyInfo { Name = connectedSys.Name, Subnet = info.Subnet };
                                        ioSystemMap[connectedSys.Name] = ioInfo;
                                    }
                                    if (!ioInfo.IoDevices.Contains(dev.Name, StringComparer.OrdinalIgnoreCase))
                                        ioInfo.IoDevices.Add(dev.Name);
                                }
                            }
                        }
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
                    TryDetectDriveObjects(item, disc, ref hasDriveObject, driveObjectNames, telegramSummaries);
                }

                info.ModulesCount = pluggedModules;
                info.Role = ClassifyDeviceRole(dev, disc.PlcSoftware, disc.HmiSoftware, hasDriveObject, hasIoConnector);

                if (disc.PlcSoftware != null)
                {
                    info.Plc = BuildPlcTopology(disc.PlcSoftware, depth);
                }
                else if (disc.HmiSoftware != null)
                {
                    info.Hmi = BuildHmiTopology(disc.HmiSoftware, depth);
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


        private static Dictionary<DeviceItem, DeviceItem> BuildDeviceItemParentMap(Device device)
        {
            var map = new Dictionary<DeviceItem, DeviceItem>();
            var stack = new Stack<DeviceItem>();
            foreach (DeviceItem root in device.DeviceItems)
                stack.Push(root);

            while (stack.Count > 0)
            {
                DeviceItem curr = stack.Pop();
                foreach (DeviceItem child in curr.DeviceItems)
                {
                    map[child] = curr;
                    stack.Push(child);
                }
            }
            return map;
        }

        private static void ResolveRackModuleAndSlot(
            DeviceItem item,
            Dictionary<DeviceItem, DeviceItem> parentMap,
            out string moduleName,
            out int slot)
        {
            // If item itself has a catalog TypeIdentifier (e.g. direct module), use it;
            // otherwise climb up to the enclosing module that has a TypeIdentifier (excluding Rail_0 at slot 0).
            DeviceItem curr = item;
            while (curr != null)
            {
                if (!string.IsNullOrWhiteSpace(curr.TypeIdentifier) && curr.PositionNumber > 0)
                {
                    moduleName = curr.Name;
                    slot = curr.PositionNumber;
                    return;
                }
                if (!parentMap.TryGetValue(curr, out curr))
                    break;
            }

            moduleName = item.Name;
            slot = item.PositionNumber;
        }

        private static string ClassifyDeviceRole(
            Device device,
            PlcSoftware plcSoftware,
            object hmiSoftware,
            bool hasDriveObject,
            bool hasIoConnector)
        {
            if (plcSoftware != null) return "PLC";
            if (hmiSoftware != null) return "HMI";
            if (hasDriveObject) return "VFD";

            var allIds = new List<string> { device.TypeIdentifier ?? string.Empty };
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                if (!string.IsNullOrWhiteSpace(item.TypeIdentifier))
                    allIds.Add(item.TypeIdentifier);
            }
            string combined = string.Join(" ", allIds);

            if (ContainsAny(combined, "Sinamics", "Drive", "G120", "S120", "S210", "G110", "G130", "G150", "6SL3"))
                return "VFD";
            if (ContainsAny(combined, "HMI", "WinCC", "Comfort", "Unified", "6AV2", "6AV6", "6AV7"))
                return "HMI";
            if (ContainsAny(combined, "S71500", "S71200", "S7300", "S7400", "ET200SP.CPU"))
                return "PLC";
            if (hasIoConnector || ContainsAny(combined, "ET200", "IM155", "IM153", "6ES7 155", "6ES7 153", "6ES7 151", "GSD:"))
                return "IO";

            return "Other";
        }

        private static PlcTopologySummary BuildPlcTopology(PlcSoftware plc, TopologyDepth depth)
        {
            var summary = new PlcTopologySummary();
            if (depth == TopologyDepth.Tree)
            {
                summary.Blocks = new List<BlockRefInfo>();
                summary.Types = new List<string>();
                summary.TechnologyObjects = new List<string>();
            }

            CollectBlockGroupTopology(plc.BlockGroup, string.Empty, summary, depth);
            CollectTypeGroupTopology(plc.TypeGroup, string.Empty, summary, depth);
            CollectTagTableGroupTopology(plc.TagTableGroup, string.Empty, summary);

            // Technology objects (via reflection for maximum V17+ compatibility across S7-1200/S7-1500)
            var toNames = EnumerateTechnologyObjectNames(plc);
            summary.TechnologyObjectsCount = toNames.Count;
            if (depth == TopologyDepth.Tree)
                summary.TechnologyObjects = toNames;

            return summary;
        }

        private static void CollectBlockGroupTopology(PlcBlockGroup group, string path, PlcTopologySummary summary, TopologyDepth depth)
        {
            int count = group.Blocks.Count;
            if (count > 0)
            {
                summary.TotalBlocks += count;
                summary.BlockGroups.Add(new FolderCountInfo
                {
                    Path = string.IsNullOrEmpty(path) ? "(root)" : path,
                    Count = count
                });
            }

            if (depth == TopologyDepth.Tree)
            {
                foreach (PlcBlock b in group.Blocks)
                {
                    summary.Blocks.Add(new BlockRefInfo
                    {
                        Path = string.IsNullOrEmpty(path) ? b.Name : $"{path}/{b.Name}",
                        Name = b.Name,
                        Language = b.ProgrammingLanguage.ToString(),
                        Number = b.Number
                    });
                }
            }

            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(path) ? sub.Name : $"{path}/{sub.Name}";
                CollectBlockGroupTopology(sub, next, summary, depth);
            }
        }

        private static void CollectTypeGroupTopology(PlcTypeGroup group, string path, PlcTopologySummary summary, TopologyDepth depth)
        {
            int count = group.Types.Count;
            if (count > 0)
            {
                summary.TotalTypes += count;
                summary.TypeGroups.Add(new FolderCountInfo
                {
                    Path = string.IsNullOrEmpty(path) ? "(root)" : path,
                    Count = count
                });
            }

            if (depth == TopologyDepth.Tree)
            {
                foreach (PlcType t in group.Types)
                {
                    summary.Types.Add(string.IsNullOrEmpty(path) ? t.Name : $"{path}/{t.Name}");
                }
            }

            foreach (PlcTypeUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(path) ? sub.Name : $"{path}/{sub.Name}";
                CollectTypeGroupTopology(sub, next, summary, depth);
            }
        }

        private static void CollectTagTableGroupTopology(PlcTagTableGroup group, string path, PlcTopologySummary summary)
        {
            foreach (PlcTagTable table in group.TagTables)
            {
                int tagCount = table.Tags.Count;
                int constCount = table.UserConstants.Count;
                summary.TotalTagTables++;
                summary.TotalTags += tagCount;
                summary.TagTables.Add(new TagTableCountInfo
                {
                    Name = table.Name,
                    Group = path,
                    TagCount = tagCount,
                    ConstantCount = constCount
                });
            }

            foreach (PlcTagTableUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(path) ? sub.Name : $"{path}/{sub.Name}";
                CollectTagTableGroupTopology(sub, next, summary);
            }
        }

        private static HmiTopologySummary BuildHmiTopology(object hmiSoftware, TopologyDepth depth)
        {
            Type swType = hmiSoftware.GetType();
            var info = new HmiTopologySummary
            {
                RuntimeType = swType.Name
            };

            bool isUnified = string.Equals(swType.Name, "HmiSoftware", StringComparison.OrdinalIgnoreCase) ||
                             (swType.FullName != null && swType.FullName.IndexOf("HmiUnified", StringComparison.OrdinalIgnoreCase) >= 0);

            if (isUnified)
            {
                return BuildUnifiedHmiTopology(hmiSoftware, info, depth);
            }

            try
            {
                object screenFolder = swType.GetProperty("ScreenFolder")?.GetValue(hmiSoftware, null);
                if (screenFolder != null)
                {
                    var screens = CollectNamesRecursive(screenFolder, "Screens", "Folders");
                    info.ScreensCount = screens.Count;
                    if (depth == TopologyDepth.Tree) info.Screens = screens;
                }

                object tplFolder = hmiSoftware.GetType().GetProperty("ScreenTemplateFolder")?.GetValue(hmiSoftware, null);
                if (tplFolder != null)
                    info.TemplatesCount = CountCollectionRecursive(tplFolder, "ScreenTemplates", "Folders");

                object popFolder = hmiSoftware.GetType().GetProperty("ScreenPopupFolder")?.GetValue(hmiSoftware, null);
                if (popFolder != null)
                    info.PopupsCount = CountCollectionRecursive(popFolder, "ScreenPopups", "Folders");

                object tagFolder = hmiSoftware.GetType().GetProperty("TagFolder")?.GetValue(hmiSoftware, null);
                if (tagFolder != null)
                {
                    var tables = CollectNamesRecursive(tagFolder, "TagTables", "Folders");
                    object defTable = tagFolder.GetType().GetProperty("DefaultTagTable")?.GetValue(tagFolder, null);
                    if (defTable != null)
                    {
                        string defName = defTable.GetType().GetProperty("Name")?.GetValue(defTable, null)?.ToString();
                        if (!string.IsNullOrEmpty(defName) && !tables.Contains(defName, StringComparer.OrdinalIgnoreCase))
                            tables.Insert(0, defName);
                    }
                    info.TagTablesCount = tables.Count;
                    if (depth == TopologyDepth.Tree) info.TagTables = tables;
                }

                object connections = hmiSoftware.GetType().GetProperty("Connections")?.GetValue(hmiSoftware, null);
                if (connections != null)
                {
                    var connNames = CollectDirectNames(connections);
                    info.ConnectionsCount = connNames.Count;
                    if (depth == TopologyDepth.Tree) info.Connections = connNames;
                }

                object scriptFolder = hmiSoftware.GetType().GetProperty("VBScriptFolder")?.GetValue(hmiSoftware, null);
                if (scriptFolder != null)
                {
                    var scripts = CollectNamesRecursive(scriptFolder, "VBScripts", "Folders");
                    info.ScriptsCount = scripts.Count;
                    if (depth == TopologyDepth.Tree) info.Scripts = scripts;
                }

                object textLists = hmiSoftware.GetType().GetProperty("TextLists")?.GetValue(hmiSoftware, null);
                if (textLists != null)
                    info.TextListsCount = GetCount(textLists);
            }
            catch
            {
                // Ignore optional HMI API differences across Classic vs Unified
            }

            return info;
        }

        private static HmiTopologySummary BuildUnifiedHmiTopology(object hmiSoftware, HmiTopologySummary info, TopologyDepth depth)
        {
            try
            {
                Type t = hmiSoftware.GetType();

                object screens = t.GetProperty("Screens")?.GetValue(hmiSoftware, null);
                if (screens != null)
                {
                    var scrNames = CollectDirectNames(screens);
                    info.ScreensCount = scrNames.Count;
                    if (depth == TopologyDepth.Tree) info.Screens = scrNames;
                }

                object tagTables = t.GetProperty("TagTables")?.GetValue(hmiSoftware, null);
                if (tagTables != null)
                {
                    var tblNames = CollectDirectNames(tagTables);
                    info.TagTablesCount = tblNames.Count;
                    if (depth == TopologyDepth.Tree) info.TagTables = tblNames;
                }

                object connections = t.GetProperty("Connections")?.GetValue(hmiSoftware, null);
                if (connections != null)
                {
                    var connNames = CollectDirectNames(connections);
                    info.ConnectionsCount = connNames.Count;
                    if (depth == TopologyDepth.Tree) info.Connections = connNames;
                }

                object scripts = t.GetProperty("Scripts")?.GetValue(hmiSoftware, null)
                    ?? t.GetProperty("ScriptModules")?.GetValue(hmiSoftware, null);
                if (scripts != null)
                {
                    var scriptNames = CollectDirectNames(scripts);
                    info.ScriptsCount = scriptNames.Count;
                    if (depth == TopologyDepth.Tree) info.Scripts = scriptNames;
                }

                object textLists = t.GetProperty("TextLists")?.GetValue(hmiSoftware, null);
                if (textLists != null)
                    info.TextListsCount = GetCount(textLists);

                int alarmCount = 0;
                object dAlarms = t.GetProperty("DiscreteAlarms")?.GetValue(hmiSoftware, null);
                object aAlarms = t.GetProperty("AnalogAlarms")?.GetValue(hmiSoftware, null);
                if (dAlarms != null || aAlarms != null)
                {
                    if (dAlarms != null) alarmCount += GetCount(dAlarms);
                    if (aAlarms != null) alarmCount += GetCount(aAlarms);
                    info.AlarmsCount = alarmCount;
                }
            }
            catch
            {
                // Ignore optional WinCC Unified API differences across TIA versions
            }

            return info;
        }

        private static List<string> CollectDirectNames(object collection)
        {
            var names = new List<string>();
            if (collection is IEnumerable en)
            {
                foreach (object obj in en)
                {
                    string n = obj?.GetType().GetProperty("Name")?.GetValue(obj, null)?.ToString();
                    if (!string.IsNullOrEmpty(n))
                        names.Add(n);
                }
            }
            return names;
        }

        private static List<string> CollectNamesRecursive(object folder, string itemsProp, string subFoldersProp, string prefix = "")
        {
            var list = new List<string>();
            var items = folder.GetType().GetProperty(itemsProp)?.GetValue(folder, null) as IEnumerable;
            if (items != null)
            {
                foreach (object item in items)
                {
                    string n = item?.GetType().GetProperty("Name")?.GetValue(item, null)?.ToString();
                    if (!string.IsNullOrEmpty(n))
                        list.Add(string.IsNullOrEmpty(prefix) ? n : $"{prefix}/{n}");
                }
            }

            var subs = folder.GetType().GetProperty(subFoldersProp)?.GetValue(folder, null) as IEnumerable;
            if (subs != null)
            {
                foreach (object sub in subs)
                {
                    string subName = sub?.GetType().GetProperty("Name")?.GetValue(sub, null)?.ToString() ?? "Folder";
                    string next = string.IsNullOrEmpty(prefix) ? subName : $"{prefix}/{subName}";
                    list.AddRange(CollectNamesRecursive(sub, itemsProp, subFoldersProp, next));
                }
            }
            return list;
        }

        private static void TryDetectDriveObjects(
            DeviceItem item,
            DiscoveredDevice disc,
            ref bool hasDriveObject,
            List<string> driveNames,
            List<string> telegramSummaries)
        {
            try
            {
                DriveObjectContainer container = item.GetService<DriveObjectContainer>();
                if (container == null) return;

                hasDriveObject = true;
                disc.DriveContainers.Add(container);

                int idx = driveNames.Count + 1;
                foreach (DriveObject drv in container.DriveObjects)
                {
                    string drvName = ResolveDriveObjectName(drv, item.Name, idx++);
                    driveNames.Add(drvName);

                    try
                    {
                        foreach (Telegram tg in drv.Telegrams)
                        {
                            telegramSummaries.Add($"{drvName}: #{tg.TelegramNumber} ({tg.Type})");
                        }
                    }
                    catch
                    {
                        // Ignore optional telegram access errors
                    }
                }
            }
            catch
            {
                // Startdrive option not installed or item has no DriveObjectContainer service
            }
        }

        public static string ResolveDriveObjectName(DriveObject drv, string fallbackOwnerName, int index)
        {
            string attrName = TryGetAttributeString(drv, "Name");
            if (!string.IsNullOrWhiteSpace(attrName))
                return attrName;

            try
            {
                DriveFunctionInterface dfi = drv.GetService<DriveFunctionInterface>();
                string typeName = dfi?.DriveObjectFunctions?.DriveObjectTypeHandler?.CurrentDriveObjectType?.Name;
                if (!string.IsNullOrWhiteSpace(typeName))
                    return !string.IsNullOrWhiteSpace(fallbackOwnerName) ? $"{fallbackOwnerName} ({typeName})" : typeName;
            }
            catch
            {
                // Ignore if DFI service is unavailable
            }

            return !string.IsNullOrWhiteSpace(fallbackOwnerName)
                ? $"{fallbackOwnerName}_DO{index}"
                : $"DriveObject_{index}";
        }

        public static List<string> EnumerateTechnologyObjectNames(PlcSoftware plc)
        {
            var names = new List<string>();
            object toGroup = plc.GetType().GetProperty("TechnologicalObjectGroup")?.GetValue(plc, null);
            if (toGroup == null) return names;

            CollectTechnologyObjectNamesRecursive(toGroup, string.Empty, names);
            return names;
        }

        private static void CollectTechnologyObjectNamesRecursive(object group, string path, List<string> names)
        {
            var items = group.GetType().GetProperty("TechnologicalObjects")?.GetValue(group, null) as IEnumerable;
            if (items != null)
            {
                foreach (object to in items)
                {
                    string n = to.GetType().GetProperty("Name")?.GetValue(to, null)?.ToString();
                    if (!string.IsNullOrEmpty(n))
                        names.Add(string.IsNullOrEmpty(path) ? n : $"{path}/{n}");
                }
            }

            var subGroups = group.GetType().GetProperty("Groups")?.GetValue(group, null) as IEnumerable;
            if (subGroups != null)
            {
                foreach (object sub in subGroups)
                {
                    string subName = sub.GetType().GetProperty("Name")?.GetValue(sub, null)?.ToString() ?? "Group";
                    string next = string.IsNullOrEmpty(path) ? subName : $"{path}/{subName}";
                    CollectTechnologyObjectNamesRecursive(sub, next, names);
                }
            }
        }

        private static int CountCollectionRecursive(object folder, string itemsProp, string subFoldersProp)
        {
            int total = 0;
            object items = folder.GetType().GetProperty(itemsProp)?.GetValue(folder, null);
            if (items != null) total += GetCount(items);

            var subs = folder.GetType().GetProperty(subFoldersProp)?.GetValue(folder, null) as IEnumerable;
            if (subs != null)
            {
                foreach (object sub in subs)
                    total += CountCollectionRecursive(sub, itemsProp, subFoldersProp);
            }
            return total;
        }

        private static int GetCount(object collection)
        {
            object countObj = collection.GetType().GetProperty("Count")?.GetValue(collection, null);
            if (countObj is int c) return c;
            if (collection is IEnumerable en)
            {
                int n = 0;
                foreach (var _ in en) n++;
                return n;
            }
            return 0;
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

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack)) return false;
            foreach (string n in needles)
            {
                if (haystack.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
