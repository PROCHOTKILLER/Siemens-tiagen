using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using TiaGen.Core.Export;

namespace TiaGen.Openness.Inspection
{
    /// <summary>Subnets, IO systems and network interfaces.</summary>
    internal static class NetworkTopologyReader
    {
        public static void ReadSubnets(
            Project project,
            ProjectTopologyReport report,
            Dictionary<string, IoSystemTopologyInfo> ioSystemMap)
        {
            foreach (Subnet subnet in project.Subnets)
            {
                var subInfo = new SubnetTopologyInfo
                {
                    Name = subnet.Name,
                    Type = ProjectTopologyService.TryGetAttributeString(subnet, "TypeIdentifier") ?? subnet.GetType().Name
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
        }

        /// <summary>IP, subnet, IoController and IoConnector data of one network interface.</summary>
        public static void ReadInterface(
            NetworkInterface netIf,
            Device dev,
            DeviceTopologyInfo info,
            Dictionary<string, IoSystemTopologyInfo> ioSystemMap,
            ref bool hasIoConnector)
        {
            foreach (Node node in netIf.Nodes)
            {
                string addr = ProjectTopologyService.TryGetAttributeString(node, "Address");
                string nodeType = ProjectTopologyService.TryGetAttributeString(node, "NodeType") ?? string.Empty;
                bool isIpv4 = !string.IsNullOrEmpty(addr) && addr.Contains(".");
                bool isEthernet = isIpv4 || nodeType.IndexOf("Ethernet", StringComparison.OrdinalIgnoreCase) >= 0;

                // [INTENT AND RATIONALE] Prefer IPv4/Ethernet address over MPI/PROFIBUS node numbers (e.g. "1" or "2")
                bool currentIsIpv4 = !string.IsNullOrEmpty(info.Ip) && info.Ip.Contains(".");
                if (!string.IsNullOrEmpty(addr) && (string.IsNullOrEmpty(info.Ip) || (!currentIsIpv4 && isEthernet)))
                {
                    info.Ip = addr;
                    string mask = ProjectTopologyService.TryGetAttributeString(node, "SubnetMask");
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
    }
}
