using System.Collections.Generic;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using TiaGen.Openness.Executors;
using TiaGen.Openness.Inspection;

namespace TiaGen.Openness.Export
{
    internal static class HardwareExporter
    {
        public static Dictionary<string, object> BuildHardwareExportObject(
            Project project,
            TopologySnapshot snapshot,
            List<DiscoveredDevice> matched)
        {
            var devicesDetailed = new List<Dictionary<string, object>>();
            foreach (var disc in matched)
            {
                var items = new List<Dictionary<string, object>>();
                foreach (KeyValuePair<DeviceItem, string> entry in HardwareExecutor.EnumerateDeviceItemPaths(disc.Device))
                {
                    DeviceItem item = entry.Key;
                    var itemObj = new Dictionary<string, object>
                    {
                        ["name"] = item.Name,
                        ["path"] = entry.Value,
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
                        itemObj["addresses"] = addrs;
                    }

                    Dictionary<string, object> attributes = HardwareAttributeReader.ReadAttributes((IEngineeringObject)item);
                    if (attributes.Count > 0) itemObj["attributes"] = attributes;
                    List<Dictionary<string, object>> channels = HardwareAttributeReader.ReadChannels(item);
                    if (channels.Count > 0) itemObj["channels"] = channels;

                    items.Add(itemObj);
                }

                devicesDetailed.Add(new Dictionary<string, object>
                {
                    ["name"] = disc.Info.Name,
                    ["group"] = disc.Info.Group,
                    ["role"] = disc.Info.Role,
                    ["typeIdentifier"] = disc.Info.TypeIdentifier,
                    ["ip"] = disc.Info.Ip,
                    ["subnetMask"] = disc.Info.SubnetMask,
                    ["subnet"] = disc.Info.Subnet,
                    ["ioSystem"] = disc.Info.IoSystem,
                    ["ioController"] = disc.Info.IoController,
                    ["items"] = items
                });
            }

            return new Dictionary<string, object>
            {
                ["projectName"] = project.Name,
                ["subnets"] = snapshot.Report.Subnets,
                ["ioSystems"] = snapshot.Report.IoSystems,
                ["devices"] = devicesDetailed
            };
        }
    }
}
