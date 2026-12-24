using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;

namespace TiaGen.Openness.Executors
{
    /// <summary>Sets IP addresses and wires PROFINET IO systems.</summary>
    internal static class ProfinetConfigurator
    {
        public static void ConfigureIpAddress(
            Device device, IpConfigSpec ip, Dictionary<string, Subnet> subnets, List<DiagnosticIssue> warnings)
        {
            Node node = NetworkInterfaces(device)
                .SelectMany(netIf => netIf.Nodes)
                .FirstOrDefault(n => n.NodeType == NetType.Ethernet);
            if (node == null)
            {
                warnings.AddWarning("DEVICE_IP_NOT_SET", $"Device '{device.Name}' has no Ethernet interface; its 'ip' settings were not applied.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(ip.Subnet)) ConnectToNamedSubnet(device, node, ip.Subnet, subnets, warnings);
            if (!string.IsNullOrWhiteSpace(ip.Address)) node.SetAttribute("Address", ip.Address);
            if (!string.IsNullOrWhiteSpace(ip.Mask)) node.SetAttribute("SubnetMask", ip.Mask);
        }

        private static void ConnectToNamedSubnet(
            Device device, Node node, string subnetName, Dictionary<string, Subnet> subnets, List<DiagnosticIssue> warnings)
        {
            if (!subnets.TryGetValue(subnetName, out Subnet subnet))
            {
                warnings.AddWarning("DEVICE_SUBNET_NOT_CONNECTED", $"Device '{device.Name}': subnet '{subnetName}' does not exist; the interface was not connected.");
            }
            else if (node.ConnectedSubnet == null)
            {
                node.ConnectToSubnet(subnet);
            }
            else if (!string.Equals(node.ConnectedSubnet.Name, subnet.Name, StringComparison.OrdinalIgnoreCase))
            {
                warnings.AddWarning("DEVICE_SUBNET_NOT_CONNECTED",
                    $"Device '{device.Name}' is already connected to subnet '{node.ConnectedSubnet.Name}'; it was not moved to '{subnet.Name}'.");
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
                string owner = $"PROFINET IoSystem '{spec.Name}'";
                Device controller = ResolveDevice(project, devices, spec.ControllerDevice)
                    ?? throw new InvalidOperationException($"{owner}: controller device '{spec.ControllerDevice}' not found.");
                Subnet subnet = ResolveSubnet(project, subnets, spec);

                IoSystem ioSystem = EnsureIoSystem(controller, subnet, spec, warnings);
                foreach (IoDeviceLinkSpec link in spec.IoDevices ?? new List<IoDeviceLinkSpec>())
                {
                    Device ioDevice = ResolveDevice(project, devices, link.Device)
                        ?? throw new InvalidOperationException($"{owner}: IO-Device '{link.Device}' not found.");
                    AttachIoDevice(ioDevice, ioSystem, ioSystem.Subnet ?? subnet, link, warnings);
                }
            }
        }

        private static Subnet ResolveSubnet(Project project, Dictionary<string, Subnet> subnets, IoSystemSpec spec)
        {
            if (string.IsNullOrWhiteSpace(spec.Subnet)) return null;
            if (subnets.TryGetValue(spec.Subnet, out Subnet subnet)) return subnet;

            return project.Subnets.Find(spec.Subnet)
                ?? throw new InvalidOperationException($"PROFINET IoSystem '{spec.Name}': subnet '{spec.Subnet}' not found.");
        }

        private static IoSystem EnsureIoSystem(Device controllerDevice, Subnet subnet, IoSystemSpec spec, List<DiagnosticIssue> warnings)
        {
            NetworkInterface netIf = NetworkInterfaces(controllerDevice).FirstOrDefault(n => n.IoControllers != null && n.IoControllers.Count > 0)
                ?? throw new InvalidOperationException(
                    $"Device '{controllerDevice.Name}' has no PROFINET IoController interface for IoSystem '{spec.Name}'.");

            // CreateIoSystem needs a controller interface that is already connected to an Ethernet subnet.
            ConnectIfFree(FindEthernetNode(netIf), subnet);

            IoController controller = netIf.IoControllers.First();
            IoSystem ioSystem = controller.IoSystem ?? controller.CreateIoSystem(spec.Name)
                ?? throw new InvalidOperationException(
                    $"Failed to create PROFINET IoSystem '{spec.Name}' on controller '{controllerDevice.Name}'. " +
                    "Ensure the controller interface is connected to an Ethernet subnet.");

            if (!string.IsNullOrWhiteSpace(spec.Name) && !string.Equals(ioSystem.Name, spec.Name, StringComparison.Ordinal))
                EngineeringAttributes.SetOrWarn(ioSystem, "Name", spec.Name, $"IoSystem '{ioSystem.Name}'", warnings);

            return ioSystem;
        }

        private static void AttachIoDevice(
            Device device, IoSystem ioSystem, Subnet subnet, IoDeviceLinkSpec link, List<DiagnosticIssue> warnings)
        {
            NetworkInterface netIf = NetworkInterfaces(device).FirstOrDefault(n => n.IoConnectors != null && n.IoConnectors.Count > 0)
                ?? throw new InvalidOperationException(
                    $"Device '{device.Name}' has no PROFINET IoConnector interface to attach to IoSystem '{ioSystem.Name}'.");

            Node node = FindEthernetNode(netIf);
            ConnectIfFree(node, subnet);

            IoConnector connector = netIf.IoConnectors.First();
            IoSystem current = connector.ConnectedToIoSystem;
            if (current != null && !string.Equals(current.Name, ioSystem.Name, StringComparison.OrdinalIgnoreCase))
            {
                connector.DisconnectFromIoSystem();
                current = null;
            }
            if (current == null) connector.ConnectToIoSystem(ioSystem);

            if (!string.IsNullOrWhiteSpace(link.PnDeviceName)) SetPnDeviceName(device, node, connector, link.PnDeviceName, warnings);
            if (link.DeviceNumber.HasValue)
                EngineeringAttributes.SetOrWarn(connector, "PnDeviceNumber", link.DeviceNumber.Value, $"Device '{device.Name}'", warnings);
        }

        // Depending on the device, the name belongs to the node or to the connector.
        private static void SetPnDeviceName(Device device, Node node, IoConnector connector, string name, List<DiagnosticIssue> warnings)
        {
            EngineeringAttributes.TrySet(node, "PnDeviceNameAutoGeneration", false, out _);
            EngineeringAttributes.TrySet(connector, "PnDeviceNameAutoGeneration", false, out _);

            if (!EngineeringAttributes.TrySet(node, "PnDeviceName", name, out _))
                EngineeringAttributes.SetOrWarn(connector, "PnDeviceName", name, $"Device '{device.Name}'", warnings);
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
