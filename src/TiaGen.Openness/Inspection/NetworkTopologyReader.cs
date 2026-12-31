using System;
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
            IoSystemRegistry ioSystems)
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
                    ioSystems.Register(ioSys, ioSys.Name, subnet.Name);
                }

                report.Subnets.Add(subInfo);
            }
        }

        /// <summary>IP, subnet, IoController and IoConnector data of one network interface.</summary>
        public static void ReadInterface(
            NetworkInterface netIf,
            DeviceTopologyInfo info,
            IoSystemRegistry ioSystems,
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
                        ioSystems.SetController(ioSys, ioSys.Name, info);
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
                        ioSystems.AddIoDevice(connectedSys, connectedSys.Name, info);
                    }
                }
            }
        }
    }
}
