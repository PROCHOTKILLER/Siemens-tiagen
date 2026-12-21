using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using TiaGen.Core.Manifest;

namespace TiaGen.Openness.Executors
{
    public sealed class HardwareExecutor
    {
        public Dictionary<string, Device> Apply(Project project, HardwareOptions hw)
        {
            var devicesByName = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
            if (hw == null) return devicesByName;

            // 1. Subnets
            var subnets = new Dictionary<string, Subnet>(StringComparer.OrdinalIgnoreCase);
            foreach (var subSpec in hw.Subnets ?? new List<SubnetSpec>())
            {
                Subnet existing = project.Subnets.Find(subSpec.Name);
                Subnet subnet = existing ?? project.Subnets.Create(subSpec.Type, subSpec.Name);
                subnets[subSpec.Name] = subnet;
            }

            // 2. Devices, modules, network & V17 CPU security
            foreach (var devSpec in hw.Devices ?? new List<DeviceSpec>())
            {
                Device device = project.Devices.Find(devSpec.Name);
                if (device == null)
                {
                    string itemName = string.IsNullOrWhiteSpace(devSpec.ItemName) ? devSpec.Name : devSpec.ItemName;
                    device = project.Devices.CreateWithItem(devSpec.TypeIdentifier, itemName, devSpec.Name);
                }

                devicesByName[devSpec.Name] = device;

                // Rack is typically the first DeviceItem on the Device
                DeviceItem rack = device.DeviceItems.FirstOrDefault();
                if (rack != null && devSpec.Modules != null)
                {
                    foreach (var modSpec in devSpec.Modules)
                    {
                        if (rack.CanPlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot))
                        {
                            DeviceItem plugged = rack.PlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot);
                            ApplyModuleAddresses(plugged, modSpec);
                        }
                    }
                }

                // Configure IP & subnet on first Ethernet NetworkInterface if specified
                if (devSpec.Ip != null)
                {
                    ConfigureIpAddress(device, devSpec.Ip, subnets);
                }

                // Configure TIA V17 PLC security (AccessLevel, MasterSecret for FW V2.9/V4.5+, DisplayPassword)
                ConfigurePlcSecurity(device, devSpec.Security);
            }

            return devicesByName;
        }

        private static void ConfigurePlcSecurity(Device device, DeviceSecuritySpec security)
        {
            // Default to FullAccess + Unprotect/Protect handling if user omitted security block
            string accessLevelName = security?.AccessLevel ?? "FullAccess";
            string masterSecretMode = security?.MasterSecretMode ?? "Skip";

            foreach (DeviceItem item in EnumerateAllDeviceItems(device))
            {
                // 1. Access level & passwords (Manual Sec. 5.12.2.1)
                PlcAccessLevelProvider accessProvider = item.GetService<PlcAccessLevelProvider>();
                if (accessProvider != null && !string.IsNullOrWhiteSpace(accessLevelName))
                {
                    if (Enum.TryParse(accessLevelName, ignoreCase: true, out PlcProtectionAccessLevel parsedLevel) &&
                        parsedLevel != PlcProtectionAccessLevel.None)
                    {
                        accessProvider.PlcProtectionAccessLevel = parsedLevel;

                        if (!string.IsNullOrWhiteSpace(security?.FullAccessPassword) &&
                            parsedLevel != PlcProtectionAccessLevel.FullAccess &&
                            parsedLevel != PlcProtectionAccessLevel.FullAccessIncludingFailsafe)
                        {
                            accessProvider.SetPassword(PlcProtectionAccessLevel.FullAccess, ToSecureString(security.FullAccessPassword));
                        }

                        if (!string.IsNullOrWhiteSpace(security?.ReadAccessPassword) &&
                            (parsedLevel == PlcProtectionAccessLevel.HMIAccess || parsedLevel == PlcProtectionAccessLevel.NoAccess))
                        {
                            accessProvider.SetPassword(PlcProtectionAccessLevel.ReadAccess, ToSecureString(security.ReadAccessPassword));
                        }

                        if (!string.IsNullOrWhiteSpace(security?.HmiAccessPassword) &&
                            parsedLevel == PlcProtectionAccessLevel.NoAccess)
                        {
                            accessProvider.SetPassword(PlcProtectionAccessLevel.HMIAccess, ToSecureString(security.HmiAccessPassword));
                        }
                    }
                }

                // 2. PLC Master Secret for confidential configuration data & TLS communication certificate (Manual Sec. 5.12.1.4)
                PlcMasterSecretConfigurator masterSecret = item.GetService<PlcMasterSecretConfigurator>();
                if (masterSecret != null)
                {
                    if (string.Equals(masterSecretMode, "Protect", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(security?.MasterSecretPassword))
                    {
                        if (masterSecret.MasterSecretConfiguration != MasterSecretConfiguration.WithPassword)
                        {
                            masterSecret.Protect(ToSecureString(security.MasterSecretPassword));
                        }
                    }
                    else if (string.Equals(masterSecretMode, "Unprotect", StringComparison.OrdinalIgnoreCase))
                    {
                        if (masterSecret.MasterSecretConfiguration == MasterSecretConfiguration.WithoutPassword)
                        {
                            masterSecret.Unprotect();
                        }
                        else if (masterSecret.MasterSecretConfiguration == MasterSecretConfiguration.WithPassword &&
                                 !string.IsNullOrWhiteSpace(security?.MasterSecretPassword))
                        {
                            masterSecret.Unprotect(ToSecureString(security.MasterSecretPassword));
                        }
                    }
                }

                // 3. Optional S7-1500 CPU display password (Manual Sec. 5.12.2.18)
                if (!string.IsNullOrWhiteSpace(security?.DisplayPassword))
                {
                    DisplayProtection displayProtection = item.GetService<DisplayProtection>();
                    if (displayProtection != null)
                    {
                        displayProtection.SetPassword(ToSecureString(security.DisplayPassword));
                    }
                }
            }
        }

        private static SecureString ToSecureString(string value)
        {
            var sec = new SecureString();
            foreach (char c in value)
                sec.AppendChar(c);
            sec.MakeReadOnly();
            return sec;
        }

        private static void ApplyModuleAddresses(DeviceItem module, ModuleSpec spec)
        {
            foreach (Address addr in module.Addresses)
            {
                if (addr.IoType == AddressIoType.Input && spec.StartAddressIn.HasValue)
                    addr.StartAddress = spec.StartAddressIn.Value;
                else if (addr.IoType == AddressIoType.Output && spec.StartAddressOut.HasValue)
                    addr.StartAddress = spec.StartAddressOut.Value;
            }
        }

        private static void ConfigureIpAddress(Device device, IpConfigSpec ip, Dictionary<string, Subnet> subnets)
        {
            foreach (DeviceItem item in EnumerateAllDeviceItems(device))
            {
                NetworkInterface netIf = item.GetService<NetworkInterface>();
                if (netIf == null || netIf.Nodes.Count == 0) continue;

                Node node = netIf.Nodes.First();
                if (node.NodeType != NetType.Ethernet) continue;

                if (!string.IsNullOrWhiteSpace(ip.Subnet) && subnets.TryGetValue(ip.Subnet, out Subnet subnet))
                {
                    node.ConnectToSubnet(subnet);
                }

                if (!string.IsNullOrWhiteSpace(ip.Address))
                    node.SetAttribute("Address", ip.Address);
                if (!string.IsNullOrWhiteSpace(ip.Mask))
                    node.SetAttribute("SubnetMask", ip.Mask);

                return;
            }
        }

        public static IEnumerable<DeviceItem> EnumerateAllDeviceItems(Device device)
        {
            var stack = new Stack<DeviceItem>();
            foreach (DeviceItem item in device.DeviceItems)
                stack.Push(item);

            while (stack.Count > 0)
            {
                DeviceItem current = stack.Pop();
                yield return current;
                foreach (DeviceItem child in current.DeviceItems)
                    stack.Push(child);
            }
        }
    }
}
