using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Inspection;

namespace TiaGen.Openness.Executors
{
    /// <summary>Sets IP addresses and wires PROFINET IO systems.</summary>
    internal static class ProfinetConfigurator
    {
        public static void ConfigureIpAddress(
            Device device, IpConfigSpec ip, Dictionary<string, Subnet> subnets, List<DiagnosticIssue> warnings)
        {
            Node node = FindIpNode(device, out NetworkInterface netIf);
            if (node == null)
            {
                warnings.AddWarning("DEVICE_IP_NOT_SET", TextFormat.Format(OpennessText.Network_NoEthernetInterface, device.Name));
                return;
            }

            if (!string.IsNullOrWhiteSpace(ip.Subnet)) ConnectToNamedSubnet(device, node, ip.Subnet, subnets, warnings);
            if (!string.IsNullOrWhiteSpace(ip.Address)) node.SetAttribute("Address", ip.Address);

            // [WARNINGS AND CONSEQUENCES] An IO device takes the mask from its IO controller, and TIA Portal refuses to write it there.
            // The device may still move to another controller, so WarnAboutSubnetMasks compares the mask after that.
            if (!string.IsNullOrWhiteSpace(ip.Mask) && !IsConnectedIoDevice(netIf) && !HasSubnetMask(node, ip.Mask, out _))
                node.SetAttribute("SubnetMask", ip.Mask);
        }

        /// <summary>Reports IO devices whose controller gives them another mask than the manifest. Call it after <see cref="ConfigureIoSystems"/>.</summary>
        public static void WarnAboutSubnetMasks(
            HardwareOptions hardware, Dictionary<string, Device> devices, List<DiagnosticIssue> warnings)
        {
            foreach (DeviceSpec spec in hardware.Devices ?? new List<DeviceSpec>())
            {
                if (string.IsNullOrWhiteSpace(spec.Ip?.Mask)) continue;

                Node node = FindIpNode(devices[spec.Name], out NetworkInterface netIf);
                if (node == null || !IsConnectedIoDevice(netIf) || HasSubnetMask(node, spec.Ip.Mask, out string actual)) continue;

                warnings.AddWarning("DEVICE_SUBNET_MASK_NOT_SET",
                    TextFormat.Format(OpennessText.Network_MaskFromController, spec.Name, actual, spec.Ip.Mask));
            }
        }

        private static Node FindIpNode(Device device, out NetworkInterface owner)
        {
            foreach (NetworkInterface netIf in NetworkInterfaces(device))
            {
                Node node = netIf.Nodes.FirstOrDefault(n => n.NodeType == NetType.Ethernet);
                if (node == null) continue;

                owner = netIf;
                return node;
            }

            owner = null;
            return null;
        }

        private static bool IsConnectedIoDevice(NetworkInterface netIf)
        {
            return netIf.IoConnectors != null && netIf.IoConnectors.Any(c => c.ConnectedToIoSystem != null);
        }

        /// <param name="actual">The mask TIA Portal reports; "?" when it cannot be read.</param>
        private static bool HasSubnetMask(Node node, string expected, out string actual)
        {
            actual = ProjectTopologyService.TryGetAttributeString(node, "SubnetMask") ?? "?";
            return string.Equals(actual, expected.Trim(), StringComparison.Ordinal);
        }

        private static void ConnectToNamedSubnet(
            Device device, Node node, string subnetName, Dictionary<string, Subnet> subnets, List<DiagnosticIssue> warnings)
        {
            if (!subnets.TryGetValue(subnetName, out Subnet subnet))
            {
                warnings.AddWarning("DEVICE_SUBNET_NOT_CONNECTED", TextFormat.Format(OpennessText.Network_SubnetDoesNotExist, device.Name, subnetName));
            }
            else if (node.ConnectedSubnet == null)
            {
                node.ConnectToSubnet(subnet);
            }
            else if (!string.Equals(node.ConnectedSubnet.Name, subnet.Name, StringComparison.OrdinalIgnoreCase))
            {
                warnings.AddWarning("DEVICE_SUBNET_NOT_CONNECTED",
                    TextFormat.Format(OpennessText.Network_AlreadyConnected, device.Name, node.ConnectedSubnet.Name, subnet.Name));
            }
        }

        public static void ConfigureIoSystems(
            Project project,
            HardwareOptions hardware,
            Dictionary<string, Device> devices,
            Dictionary<string, Subnet> subnets,
            List<DiagnosticIssue> warnings)
        {
            foreach (IoSystemSpec spec in hardware.IoSystems ?? new List<IoSystemSpec>())
            {
                Device controller = ResolveDevice(project, devices, spec.ControllerDevice)
                    ?? throw new InvalidOperationException(TextFormat.Format(OpennessText.Network_ControllerNotFound, spec.Name, spec.ControllerDevice));
                Subnet subnet = ResolveSubnet(project, subnets, spec);

                IoSystem ioSystem = EnsureIoSystem(controller, subnet, spec, warnings);
                foreach (IoDeviceLinkSpec link in spec.IoDevices ?? new List<IoDeviceLinkSpec>())
                {
                    Device ioDevice = ResolveDevice(project, devices, link.Device)
                        ?? throw new InvalidOperationException(TextFormat.Format(OpennessText.Network_IoDeviceNotFound, spec.Name, link.Device));
                    AttachIoDevice(ioDevice, ioSystem, ioSystem.Subnet ?? subnet, link, warnings);
                }
            }
        }

        private static Subnet ResolveSubnet(Project project, Dictionary<string, Subnet> subnets, IoSystemSpec spec)
        {
            if (string.IsNullOrWhiteSpace(spec.Subnet)) return null;
            if (subnets.TryGetValue(spec.Subnet, out Subnet subnet)) return subnet;

            return project.Subnets.Find(spec.Subnet)
                ?? throw new InvalidOperationException(TextFormat.Format(OpennessText.Network_SubnetNotFound, spec.Name, spec.Subnet));
        }

        private static IoSystem EnsureIoSystem(Device controllerDevice, Subnet subnet, IoSystemSpec spec, List<DiagnosticIssue> warnings)
        {
            NetworkInterface netIf = NetworkInterfaces(controllerDevice).FirstOrDefault(n => n.IoControllers != null && n.IoControllers.Count > 0)
                ?? throw new InvalidOperationException(
                    TextFormat.Format(OpennessText.Network_NoIoController, controllerDevice.Name, spec.Name));

            // [WARNINGS AND CONSEQUENCES] CreateIoSystem needs a controller interface that is already connected to an Ethernet subnet.
            ConnectIfFree(FindEthernetNode(netIf), subnet);

            IoController controller = netIf.IoControllers.First();
            IoSystem ioSystem = controller.IoSystem ?? controller.CreateIoSystem(spec.Name)
                ?? throw new InvalidOperationException(
                    TextFormat.Format(OpennessText.Network_IoSystemNotCreated, spec.Name, controllerDevice.Name));

            if (!string.IsNullOrWhiteSpace(spec.Name) && !string.Equals(ioSystem.Name, spec.Name, StringComparison.Ordinal))
                EngineeringAttributes.SetOrWarn(ioSystem, "Name", spec.Name, TextFormat.Format(OpennessText.Network_IoSystemOwner, ioSystem.Name), warnings);

            return ioSystem;
        }

        private static void AttachIoDevice(
            Device device, IoSystem ioSystem, Subnet subnet, IoDeviceLinkSpec link, List<DiagnosticIssue> warnings)
        {
            NetworkInterface netIf = NetworkInterfaces(device).FirstOrDefault(n => n.IoConnectors != null && n.IoConnectors.Count > 0)
                ?? throw new InvalidOperationException(
                    TextFormat.Format(OpennessText.Network_NoIoConnector, device.Name, ioSystem.Name));

            Node node = FindEthernetNode(netIf);
            ConnectIfFree(node, subnet);

            IoConnector connector = netIf.IoConnectors.First();
            IoSystem current = connector.ConnectedToIoSystem;
            // [WARNINGS AND CONSEQUENCES] Do not compare names: TIA Portal calls every IO system "PROFINET IO-System", so a device
            // of another controller would look connected already. Openness objects are compared with Equals, not with ==.
            if (current != null && !current.Equals(ioSystem))
            {
                connector.DisconnectFromIoSystem();
                current = null;
            }
            if (current == null) connector.ConnectToIoSystem(ioSystem);

            if (!string.IsNullOrWhiteSpace(link.PnDeviceName)) SetPnDeviceName(device, node, connector, link.PnDeviceName, warnings);
            if (link.DeviceNumber.HasValue)
                EngineeringAttributes.SetOrWarn(connector, "PnDeviceNumber", link.DeviceNumber.Value, TextFormat.Format(OpennessText.Network_DeviceOwner, device.Name), warnings);
        }

        // [ERROR HANDLING AND EDGE CASES] Depending on the device, the name belongs to the node or to the connector.
        private static void SetPnDeviceName(Device device, Node node, IoConnector connector, string name, List<DiagnosticIssue> warnings)
        {
            EngineeringAttributes.TrySet(node, "PnDeviceNameAutoGeneration", false, out _);
            EngineeringAttributes.TrySet(connector, "PnDeviceNameAutoGeneration", false, out _);

            if (!EngineeringAttributes.TrySet(node, "PnDeviceName", name, out _))
                EngineeringAttributes.SetOrWarn(connector, "PnDeviceName", name, TextFormat.Format(OpennessText.Network_DeviceOwner, device.Name), warnings);
        }

        private static void ConnectIfFree(Node node, Subnet subnet)
        {
            if (node != null && subnet != null && node.ConnectedSubnet == null) node.ConnectToSubnet(subnet);
        }

        private static Device ResolveDevice(Project project, Dictionary<string, Device> devices, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            return devices.TryGetValue(name, out Device known) ? known : DeviceFinder.Find(project, name);
        }

        private static IEnumerable<NetworkInterface> NetworkInterfaces(Device device)
        {
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                NetworkInterface netIf = item.GetService<NetworkInterface>();
                if (netIf != null) yield return netIf;
            }
        }

        private static Node FindEthernetNode(NetworkInterface netIf)
        {
            return netIf.Nodes?.FirstOrDefault(n => n.NodeType == NetType.Ethernet) ?? netIf.Nodes?.FirstOrDefault();
        }
    }
}
