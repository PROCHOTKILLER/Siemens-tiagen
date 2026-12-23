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
            foreach (Subnet existingSubnet in project.Subnets)
            {
                subnets[existingSubnet.Name] = existingSubnet;
            }
            foreach (var subSpec in hw.Subnets ?? new List<SubnetSpec>())
            {
                Subnet existing = project.Subnets.Find(subSpec.Name);
                Subnet subnet = existing ?? project.Subnets.Create(subSpec.Type, subSpec.Name);
                subnets[subSpec.Name] = subnet;
            }

            // 2. Devices, modules, network & V17 CPU security
            foreach (var devSpec in hw.Devices ?? new List<DeviceSpec>())
            {
                Device device = FindDeviceAnywhere(project, devSpec.Name);
                if (device == null)
                {
                    DeviceComposition targetDevices = string.IsNullOrWhiteSpace(devSpec.Group)
                        ? project.Devices
                        : EnsureDeviceUserGroup(project, devSpec.Group).Devices;

                    if (devSpec.FromMasterCopy != null)
                    {
                        if (libraries == null)
                            throw new InvalidOperationException("GlobalLibraryRegistry is required when using device.fromMasterCopy.");

                        MasterCopy copy = libraries.ResolveMasterCopy(devSpec.FromMasterCopy.Library, devSpec.FromMasterCopy.Path);
                        device = targetDevices.CreateFrom(copy);

                        if (!string.IsNullOrWhiteSpace(devSpec.Name) &&
                            !string.Equals(device.Name, devSpec.Name, StringComparison.Ordinal))
                        {
                            device.Name = devSpec.Name;
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(devSpec.TypeIdentifier))
                    {
                        string itemName = string.IsNullOrWhiteSpace(devSpec.ItemName) ? devSpec.Name : devSpec.ItemName;
                        device = targetDevices.CreateWithItem(devSpec.TypeIdentifier, itemName, devSpec.Name);
                    }
                    else
                    {
                        throw new InvalidOperationException(
                            $"Device '{devSpec.Name}' was not found in project (e.g. from AML import) and has no typeIdentifier or fromMasterCopy.");
                    }
                }

                devicesByName[devSpec.Name] = device;

                // Rack is typically the first DeviceItem on the Device; S7-1200 Signal Boards plug into the CPU DeviceItem
                DeviceItem rack = device.DeviceItems.FirstOrDefault();
                if (rack != null && devSpec.Modules != null)
                {
                    foreach (var modSpec in devSpec.Modules)
                    {
                        DeviceItem targetParent = ResolveModulePlugParent(device, rack, modSpec);
                        if (targetParent == null)
                        {
                            throw new InvalidOperationException(
                                $"Cannot plug module '{modSpec.Name}' ({modSpec.TypeIdentifier}) into slot {modSpec.Slot} (parent '{modSpec.Parent ?? "Rack"}') of '{devSpec.Name}'.");
                        }

                        DeviceItem plugged = targetParent.PlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot);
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

            // 3. PROFINET IO-Systems (create IoSystem on controller & attach IO-Devices)
            ConfigureProfinetIoSystems(project, hw, devicesByName, subnets);

            return devicesByName;
        }


        private static DeviceItem ResolveModulePlugParent(Device device, DeviceItem rack, ModuleSpec modSpec)
        {
            bool preferCpu = string.Equals(modSpec.Parent, "Cpu", StringComparison.OrdinalIgnoreCase);

            if (!preferCpu && rack.CanPlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot))
                return rack;

            foreach (DeviceItem candidate in EnumerateAllDeviceItems(device))
            {
                if (candidate == rack && !preferCpu) continue;
                try
                {
                    if (candidate.CanPlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot))
                        return candidate;
                }
                catch { }
            }

            if (preferCpu && rack.CanPlugNew(modSpec.TypeIdentifier, modSpec.Name, modSpec.Slot))
                return rack;

            return null;
        }

        private static void ConfigureProfinetIoSystems(
            Project project,
            HardwareOptions hw,
            Dictionary<string, Device> devicesByName,
            Dictionary<string, Subnet> subnets)
        {
            if (hw.IoSystems == null || hw.IoSystems.Count == 0) return;

            foreach (var ioSpec in hw.IoSystems)
            {
                Device ctrlDevice = ResolveDevice(project, devicesByName, ioSpec.ControllerDevice)
                    ?? throw new InvalidOperationException($"PROFINET IoSystem '{ioSpec.Name}': controller device '{ioSpec.ControllerDevice}' not found.");

                NetworkInterface ctrlNetIf = FindNetworkInterfaceWithController(ctrlDevice)
                    ?? throw new InvalidOperationException($"Device '{ctrlDevice.Name}' has no PROFINET IoController interface for IoSystem '{ioSpec.Name}'.");

                Subnet targetSubnet = null;
                if (!string.IsNullOrWhiteSpace(ioSpec.Subnet))
                {
                    subnets.TryGetValue(ioSpec.Subnet, out targetSubnet);
                    if (targetSubnet == null)
                        targetSubnet = project.Subnets.Find(ioSpec.Subnet);
                    if (targetSubnet == null)
                        throw new InvalidOperationException($"PROFINET IoSystem '{ioSpec.Name}': subnet '{ioSpec.Subnet}' not found.");
                }

                // Ensure controller node is connected to the Ethernet subnet before CreateIoSystem
                Node ctrlNode = FindEthernetNode(ctrlNetIf);
                if (ctrlNode != null && targetSubnet != null && ctrlNode.ConnectedSubnet == null)
                {
                    ctrlNode.ConnectToSubnet(targetSubnet);
                }

                IoController controller = ctrlNetIf.IoControllers.First();
                IoSystem ioSystem = controller.IoSystem ?? controller.CreateIoSystem(ioSpec.Name);

                if (ioSystem == null)
                {
                    throw new InvalidOperationException(
                        $"Failed to create PROFINET IoSystem '{ioSpec.Name}' on controller '{ctrlDevice.Name}'. Ensure the controller interface is connected to an Ethernet subnet.");
                }

                if (!string.IsNullOrWhiteSpace(ioSpec.Name) &&
                    !string.Equals(ioSystem.Name, ioSpec.Name, StringComparison.Ordinal))
                {
                    try { ioSystem.SetAttribute("Name", ioSpec.Name); } catch { }
                }

                Subnet ioSubnet = ioSystem.Subnet ?? targetSubnet;

                foreach (var link in ioSpec.IoDevices ?? new List<IoDeviceLinkSpec>())
                {
                    Device ioDev = ResolveDevice(project, devicesByName, link.Device)
                        ?? throw new InvalidOperationException($"PROFINET IoSystem '{ioSpec.Name}': IO-Device '{link.Device}' not found.");

                    NetworkInterface devNetIf = FindNetworkInterfaceWithConnector(ioDev)
                        ?? throw new InvalidOperationException($"Device '{ioDev.Name}' has no PROFINET IoConnector interface to attach to IoSystem '{ioSpec.Name}'.");

                    Node devNode = FindEthernetNode(devNetIf);
                    if (devNode != null && ioSubnet != null && devNode.ConnectedSubnet == null)
                    {
                        devNode.ConnectToSubnet(ioSubnet);
                    }

                    IoConnector connector = devNetIf.IoConnectors.First();
                    if (connector.ConnectedToIoSystem == null)
                    {
                        connector.ConnectToIoSystem(ioSystem);
                    }
                    else if (!string.Equals(connector.ConnectedToIoSystem.Name, ioSystem.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        connector.DisconnectFromIoSystem();
                        connector.ConnectToIoSystem(ioSystem);
                    }

                    if (!string.IsNullOrWhiteSpace(link.PnDeviceName))
                    {
                        TrySetAttribute(devNode, "PnDeviceNameAutoGeneration", false);
                        TrySetAttribute(connector, "PnDeviceNameAutoGeneration", false);
                        if (!TrySetAttribute(devNode, "PnDeviceName", link.PnDeviceName))
                        {
                            TrySetAttribute(connector, "PnDeviceName", link.PnDeviceName);
                        }
                    }

                    if (link.DeviceNumber.HasValue)
                    {
                        TrySetAttribute(connector, "PnDeviceNumber", link.DeviceNumber.Value);
                    }
                }
            }
        }

        public static Device FindDeviceAnywhere(Project project, string name)
        {
            if (project == null || string.IsNullOrWhiteSpace(name)) return null;

            Device direct = project.Devices.Find(name);
            if (direct != null) return direct;

            foreach (DeviceUserGroup grp in project.DeviceGroups)
            {
                Device found = FindDeviceInGroupRecursive(grp, name);
                if (found != null) return found;
            }

            return null;
        }

        private static Device FindDeviceInGroupRecursive(DeviceUserGroup group, string name)
        {
            Device direct = group.Devices.Find(name);
            if (direct != null) return direct;

            foreach (DeviceUserGroup sub in group.Groups)
            {
                Device found = FindDeviceInGroupRecursive(sub, name);
                if (found != null) return found;
            }

            return null;
        }

        public static DeviceUserGroup EnsureDeviceUserGroup(Project project, string slashPath)
        {
            string[] parts = slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            DeviceUserGroup current = null;
            foreach (string rawPart in parts)
            {
                string part = rawPart.Trim();
                DeviceUserGroupComposition groups = current == null ? project.DeviceGroups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        private static Device ResolveDevice(Project project, Dictionary<string, Device> devicesByName, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            if (devicesByName != null && devicesByName.TryGetValue(name, out Device cached))
                return cached;
            return FindDeviceAnywhere(project, name);
        }

        private static NetworkInterface FindNetworkInterfaceWithController(Device device)
        {
            foreach (DeviceItem item in EnumerateAllDeviceItems(device))
            {
                NetworkInterface netIf = item.GetService<NetworkInterface>();
                if (netIf != null && netIf.IoControllers != null && netIf.IoControllers.Count > 0)
                    return netIf;
            }
            return null;
        }

        private static NetworkInterface FindNetworkInterfaceWithConnector(Device device)
        {
            foreach (DeviceItem item in EnumerateAllDeviceItems(device))
            {
                NetworkInterface netIf = item.GetService<NetworkInterface>();
                if (netIf != null && netIf.IoConnectors != null && netIf.IoConnectors.Count > 0)
                    return netIf;
            }
            return null;
        }

        private static Node FindEthernetNode(NetworkInterface netIf)
        {
            if (netIf?.Nodes == null) return null;
            foreach (Node node in netIf.Nodes)
            {
                if (node.NodeType == NetType.Ethernet)
                    return node;
            }
            return netIf.Nodes.FirstOrDefault();
        }

        private static bool TrySetAttribute(IEngineeringObject obj, string attrName, object value)
        {
            if (obj == null) return false;
            try
            {
                obj.SetAttribute(attrName, value);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void ConfigurePlcSecurity(Device device, DeviceSecuritySpec security)
        {
            bool explicitSecurity = security != null;
            string accessLevelName = security?.AccessLevel ?? "FullAccess";
            string masterSecretMode = security?.MasterSecretMode ?? "Skip";

            foreach (DeviceItem item in EnumerateAllDeviceItems(device))
            {
                // 1. Access level & passwords (TIA V17-V18 legacy; resilient to TIA V19-V20 UMAC CPUs FW V3.1+/V4.7+)
                PlcAccessLevelProvider accessProvider = item.GetService<PlcAccessLevelProvider>();
                if (accessProvider != null && !string.IsNullOrWhiteSpace(accessLevelName))
                {
                    if (security?.EnableLegacyAccessControl == true ||
                        (explicitSecurity && !string.IsNullOrWhiteSpace(security.FullAccessPassword)))
                    {
                        TryEnableLegacyAccessControl(item, accessProvider);
                    }

                    if (Enum.TryParse(accessLevelName, ignoreCase: true, out PlcProtectionAccessLevel parsedLevel) &&
                        parsedLevel != PlcProtectionAccessLevel.None)
                    {
                        try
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
                        catch (Exception ex) when (!explicitSecurity ||
                            (parsedLevel == PlcProtectionAccessLevel.FullAccess && string.IsNullOrWhiteSpace(security?.FullAccessPassword)))
                        {
                            // TIA Portal V19/V20 CPUs with UMAC enabled by default may reject legacy PlcProtectionAccessLevel writes
                            // when no explicit legacy password protection was requested.
                            _ = ex;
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


        private static void TryEnableLegacyAccessControl(DeviceItem item, PlcAccessLevelProvider accessProvider)
        {
            // TIA Portal V19+ CPUs (S7-1500 FW V3.1+, S7-1200 FW V4.7+) require enabling legacy access control
            // before setting legacy password-based access levels.
            foreach (object target in new object[] { accessProvider, item })
            {
                if (!(target is IEngineeringObject engObj)) continue;
                try
                {
                    foreach (EngineeringAttributeInfo attr in engObj.GetAttributeInfos())
                    {
                        if (attr.AccessMode == EngineeringAttributeAccessMode.Read) continue;
                        string n = attr.Name ?? string.Empty;
                        if (n.IndexOf("Legacy", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            n.IndexOf("Access", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            object cur = engObj.GetAttribute(n);
                            if (cur is bool b && !b)
                            {
                                engObj.SetAttribute(n, true);
                                return;
                            }
                        }
                    }
                }
                catch { }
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

            foreach (MethodInfo method in displayProtection.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (method.GetParameters().Length == 0 &&
                    method.Name.IndexOf("Enable", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    method.Invoke(displayProtection, null);
                    return;
                }
            }

            if (displayProtection is IEngineeringObject serviceObj && TryEnableDisplayAttribute(serviceObj, requireDisplayPrefix: false))
            {
                return;
            }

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

                Node node = FindEthernetNode(netIf);
                if (node == null || node.NodeType != NetType.Ethernet) continue;

                if (!string.IsNullOrWhiteSpace(ip.Subnet) && subnets.TryGetValue(ip.Subnet, out Subnet subnet))
                {
                    if (node.ConnectedSubnet == null)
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
