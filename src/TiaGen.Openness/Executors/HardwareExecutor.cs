using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.Library.MasterCopies;
using TiaGen.Core.Manifest;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    public sealed class HardwareExecutor
    {
        public Dictionary<string, Device> Apply(Project project, HardwareOptions hw, GlobalLibraryRegistry libraries = null)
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
                    if (devSpec.FromMasterCopy != null)
                    {
                        if (libraries == null)
                            throw new InvalidOperationException("GlobalLibraryRegistry is required when using device.fromMasterCopy.");

                        MasterCopy copy = libraries.ResolveMasterCopy(devSpec.FromMasterCopy.Library, devSpec.FromMasterCopy.Path);
                        device = project.Devices.CreateFrom(copy);

                        if (!string.IsNullOrWhiteSpace(devSpec.Name) &&
                            !string.Equals(device.Name, devSpec.Name, StringComparison.Ordinal))
                        {
                            device.Name = devSpec.Name;
                        }
                    }
                    else
                    {
                        string itemName = string.IsNullOrWhiteSpace(devSpec.ItemName) ? devSpec.Name : devSpec.ItemName;
                        device = project.Devices.CreateWithItem(devSpec.TypeIdentifier, itemName, devSpec.Name);
                    }
                }

                devicesByName[devSpec.Name] = device;

                // Rack is typically the first DeviceItem on the Device
                DeviceItem rack = device.DeviceItems.FirstOrDefault();
                if (rack != null && devSpec.Modules != null)
                {
                    foreach (var modSpec in devSpec.Modules)
                    {
                        if (!rack.CanPlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot))
                        {
                            throw new InvalidOperationException(
                                $"Cannot plug module '{modSpec.Name}' ({modSpec.TypeIdentifier}) into slot {modSpec.Slot} of '{devSpec.Name}'.");
                        }

                        DeviceItem plugged = rack.PlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot);
                        ApplyModuleAddresses(plugged, modSpec);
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
                        ApplyDisplayPassword(item, displayProtection, security.DisplayPassword);
                    }
                }
            }
        }

        private static void ApplyDisplayPassword(DeviceItem item, DisplayProtection displayProtection, string password)
        {
            EnableDisplayAuthentication(item, displayProtection);

            try
            {
                displayProtection.SetPassword(ToSecureString(password));
            }
            catch (Exception ex)
            {
                string serviceMembers = string.Join(", ",
                    displayProtection.GetType()
                        .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                        .Select(m => $"{m.MemberType}:{m.Name}"));

                var itemAttrs = item.GetAttributeInfos()
                    .Select(a => $"{a.Name}({a.AccessMode})")
                    .Where(n =>
                        n.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Auth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Pass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("Prot", StringComparison.OrdinalIgnoreCase) >= 0)
                    .ToList();

                throw new InvalidOperationException(
                    $"DisplayProtection.SetPassword failed on '{item.Name}': {ex.Message} | " +
                    $"ServiceMembers=[{serviceMembers}] | ItemSecurityAttrs=[{string.Join(", ", itemAttrs)}]",
                    ex);
            }
        }

        private static void EnableDisplayAuthentication(DeviceItem item, DisplayProtection displayProtection)
        {
            // 1. Check writable boolean property on DisplayProtection service itself
            foreach (PropertyInfo prop in displayProtection.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.CanWrite && prop.PropertyType == typeof(bool) &&
                    (prop.Name.IndexOf("Auth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     prop.Name.IndexOf("Protect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     prop.Name.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     prop.Name.IndexOf("Enable", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    prop.SetValue(displayProtection, true);
                    return;
                }
            }

            // 2. Check parameterless enable method on DisplayProtection service (e.g. EnableAuthentication)
            foreach (MethodInfo method in displayProtection.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.GetParameters().Length == 0 &&
                    method.Name.IndexOf("Enable", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    method.Invoke(displayProtection, null);
                    return;
                }
            }

            // 3. Check EngineeringAttribute on DisplayProtection (if IEngineeringObject)
            if (displayProtection is IEngineeringObject serviceObj && TryEnableDisplayAttribute(serviceObj, requireDisplayPrefix: false))
            {
                return;
            }

            // 4. Check display-authentication EngineeringAttribute on the DeviceItem itself
            TryEnableDisplayAttribute(item, requireDisplayPrefix: true);
        }

        private static bool TryEnableDisplayAttribute(IEngineeringObject obj, bool requireDisplayPrefix)
        {
            foreach (EngineeringAttributeInfo attr in obj.GetAttributeInfos())
            {
                if (attr.AccessMode == EngineeringAttributeAccessMode.Read) continue;

                string name = attr.Name ?? string.Empty;
                bool looksLikeAuthOrProt =
                    name.IndexOf("Auth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Protect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    name.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!looksLikeAuthOrProt) continue;

                bool hasDisplayPrefix = name.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0;
                if (requireDisplayPrefix && !hasDisplayPrefix &&
                    !string.Equals(name, "IsAuthenticationEnabled", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(name, "AuthenticationEnabled", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    object currentVal = obj.GetAttribute(name);
                    if (currentVal is bool b)
                    {
                        if (!b) obj.SetAttribute(name, true);
                        return true;
                    }
                }
                catch
                {
                    // Skip non-boolean or read-restricted attributes and continue probing
                }
            }

            return false;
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
            if (!spec.StartAddressIn.HasValue && !spec.StartAddressOut.HasValue)
                return;

            bool appliedIn = !spec.StartAddressIn.HasValue;
            bool appliedOut = !spec.StartAddressOut.HasValue;

            // On S7-1500 modules, IO Addresses reside on child submodule DeviceItems (positionNumber 1),
            // not on the outer module DeviceItem returned by PlugNew().
            foreach (DeviceItem item in EnumerateSubtree(module))
            {
                foreach (Address addr in item.Addresses)
                {
                    if (!appliedIn && addr.IoType == AddressIoType.Input && spec.StartAddressIn.HasValue)
                    {
                        addr.StartAddress = spec.StartAddressIn.Value;
                        appliedIn = true;
                    }
                    else if (!appliedOut && addr.IoType == AddressIoType.Output && spec.StartAddressOut.HasValue)
                    {
                        addr.StartAddress = spec.StartAddressOut.Value;
                        appliedOut = true;
                    }
                }
            }

            if (!appliedIn)
            {
                throw new InvalidOperationException(
                    $"Module '{spec.Name}' ({spec.TypeIdentifier}) has no Input Address to assign startAddressIn={spec.StartAddressIn}.");
            }

            if (!appliedOut)
            {
                throw new InvalidOperationException(
                    $"Module '{spec.Name}' ({spec.TypeIdentifier}) has no Output Address to assign startAddressOut={spec.StartAddressOut}.");
            }
        }

        private static IEnumerable<DeviceItem> EnumerateSubtree(DeviceItem root)
        {
            var stack = new Stack<DeviceItem>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                DeviceItem current = stack.Pop();
                yield return current;
                foreach (DeviceItem child in current.DeviceItems)
                    stack.Push(child);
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
