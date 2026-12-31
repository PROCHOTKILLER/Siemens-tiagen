using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.Library.MasterCopies;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;
using TiaGen.Openness.Libraries;

namespace TiaGen.Openness.Executors
{
    /// <summary>Creates subnets, devices and modules from the manifest.</summary>
    public sealed class HardwareExecutor
    {
        /// <returns>The devices named in the manifest, by name.</returns>
        public Dictionary<string, Device> Apply(
            Project project,
            HardwareOptions hardware,
            IReadOnlyList<ResolvedDeviceSettings> itemSettings,
            GlobalLibraryRegistry libraries,
            List<DiagnosticIssue> warnings)
        {
            var devices = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
            if (hardware == null) return devices;

            Dictionary<string, Subnet> subnets = EnsureSubnets(project, hardware);
            foreach (DeviceSpec spec in hardware.Devices ?? new List<DeviceSpec>())
            {
                Device device = DeviceFinder.Find(project, spec.Name) ?? CreateDevice(project, spec, libraries);
                devices[spec.Name] = device;

                PlugModules(device, spec);
                if (spec.Ip != null) ProfinetConfigurator.ConfigureIpAddress(device, spec.Ip, subnets, warnings);
                PlcSecurityConfigurator.Configure(device, spec.Security, warnings);
            }

            ProfinetConfigurator.ConfigureIoSystems(project, hardware, devices, subnets, warnings);
            ProfinetConfigurator.WarnAboutSubnetMasks(hardware, devices, warnings);

            // [INTENT AND RATIONALE] Last, because plugging, addressing and IO-system assignment change which attributes exist and their values.
            HardwareItemSettingsApplier.Apply(devices, itemSettings, warnings);
            foreach (DeviceSpec spec in hardware.Devices ?? new List<DeviceSpec>())
            {
                if (spec.Drive != null) DriveConfigurator.Apply(devices[spec.Name], spec.Drive, warnings);
            }
            return devices;
        }

        private static Dictionary<string, Subnet> EnsureSubnets(Project project, HardwareOptions hardware)
        {
            var subnets = new Dictionary<string, Subnet>(StringComparer.OrdinalIgnoreCase);
            foreach (Subnet existing in project.Subnets)
                subnets[existing.Name] = existing;

            foreach (SubnetSpec spec in hardware.Subnets ?? new List<SubnetSpec>())
                subnets[spec.Name] = project.Subnets.Find(spec.Name) ?? project.Subnets.Create(spec.Type, spec.Name);

            return subnets;
        }

        private static Device CreateDevice(Project project, DeviceSpec spec, GlobalLibraryRegistry libraries)
        {
            DeviceComposition target = string.IsNullOrWhiteSpace(spec.Group)
                ? project.Devices
                : EnsureDeviceUserGroup(project, spec.Group).Devices;

            if (spec.FromMasterCopy != null)
            {
                if (libraries == null)
                    throw new InvalidOperationException(OpennessText.Hardware_RegistryRequired);

                MasterCopy copy = libraries.ResolveMasterCopy(spec.FromMasterCopy.Library, spec.FromMasterCopy.Path);
                Device device = target.CreateFrom(copy);
                if (!string.IsNullOrWhiteSpace(spec.Name) && !string.Equals(device.Name, spec.Name, StringComparison.Ordinal))
                    device.Name = spec.Name;
                return device;
            }

            if (string.IsNullOrWhiteSpace(spec.TypeIdentifier))
            {
                throw new InvalidOperationException(TextFormat.Format(OpennessText.Hardware_DeviceWithoutSource, spec.Name));
            }

            string itemName = string.IsNullOrWhiteSpace(spec.ItemName) ? spec.Name : spec.ItemName;
            return target.CreateWithItem(spec.TypeIdentifier, itemName, spec.Name);
        }

        private static DeviceUserGroup EnsureDeviceUserGroup(Project project, string slashPath)
        {
            DeviceUserGroup current = null;
            foreach (string part in slashPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()))
            {
                DeviceUserGroupComposition groups = current == null ? project.DeviceGroups : current.Groups;
                current = groups.Find(part) ?? groups.Create(part);
            }
            return current;
        }

        private static void PlugModules(Device device, DeviceSpec spec)
        {
            // [ERROR HANDLING AND EDGE CASES] The rack is the first item of a device; S7-1200 signal boards plug into the CPU item.
            DeviceItem rack = device.DeviceItems.FirstOrDefault();
            if (rack == null || spec.Modules == null) return;

            foreach (ModuleSpec module in spec.Modules)
            {
                DeviceItem parent = FindPlugParent(device, rack, module, out string refusal);
                if (parent == null)
                {
                    throw new InvalidOperationException(TextFormat.Format(OpennessText.Hardware_CannotPlugModule,
                        module.Name, module.TypeIdentifier, module.Slot, module.Parent ?? "Rack", spec.Name, refusal));
                }

                ApplyModuleAddresses(parent.PlugNew(module.TypeIdentifier, module.Name, module.Slot), module);
            }
        }

        /// <param name="refusal">The last error of TIA Portal while probing, for the message when nothing accepts the module.</param>
        private static DeviceItem FindPlugParent(Device device, DeviceItem rack, ModuleSpec module, out string refusal)
        {
            refusal = string.Empty;
            bool preferCpu = string.Equals(module.Parent, "Cpu", StringComparison.OrdinalIgnoreCase);

            if (!preferCpu && rack.CanPlugNew(module.TypeIdentifier, module.Name, module.Slot))
                return rack;

            foreach (DeviceItem candidate in EnumerateAllDeviceItems(device))
            {
                if (candidate == rack && !preferCpu) continue;
                try
                {
                    if (candidate.CanPlugNew(module.TypeIdentifier, module.Name, module.Slot))
                        return candidate;
                }
                catch (Exception ex)
                {
                    // [ERROR HANDLING AND EDGE CASES] An item that takes no modules may throw instead of answering "no"; go on with the next one.
                    refusal = " " + TextFormat.Format(OpennessText.Hardware_LastTiaAnswer, candidate.Name, ex.Message);
                }
            }

            return preferCpu && rack.CanPlugNew(module.TypeIdentifier, module.Name, module.Slot) ? rack : null;
        }

        private static void ApplyModuleAddresses(DeviceItem module, ModuleSpec spec)
        {
            List<Address> addresses = EnumerateSubtree(new[] { module }).SelectMany(item => item.Addresses.Cast<Address>()).ToList();
            SetStartAddress(addresses, AddressIoType.Input, spec.StartAddressIn, spec);
            SetStartAddress(addresses, AddressIoType.Output, spec.StartAddressOut, spec);
        }

        private static void SetStartAddress(List<Address> addresses, AddressIoType ioType, int? start, ModuleSpec spec)
        {
            if (!start.HasValue) return;

            Address address = addresses.FirstOrDefault(a => a.IoType == ioType)
                ?? throw new InvalidOperationException(
                    TextFormat.Format(OpennessText.Hardware_NoAddressToAssign, spec.Name, spec.TypeIdentifier, ioType, start));
            address.StartAddress = start.Value;
        }

        public static IEnumerable<DeviceItem> EnumerateAllDeviceItems(Device device)
        {
            return EnumerateSubtree(device.DeviceItems);
        }

        /// <summary>
        /// The same items in the same order as <see cref="EnumerateAllDeviceItems"/>, each with its names from the
        /// device root joined by "/". The export writes this path and itemSettings are matched against it.
        /// </summary>
        public static IEnumerable<KeyValuePair<DeviceItem, string>> EnumerateDeviceItemPaths(Device device)
        {
            var stack = new Stack<KeyValuePair<DeviceItem, string>>(
                device.DeviceItems.Cast<DeviceItem>().Select(i => new KeyValuePair<DeviceItem, string>(i, i.Name)));
            while (stack.Count > 0)
            {
                KeyValuePair<DeviceItem, string> current = stack.Pop();
                yield return current;
                foreach (DeviceItem child in current.Key.DeviceItems)
                    stack.Push(new KeyValuePair<DeviceItem, string>(child, current.Value + "/" + child.Name));
            }
        }

        private static IEnumerable<DeviceItem> EnumerateSubtree(IEnumerable<DeviceItem> roots)
        {
            var stack = new Stack<DeviceItem>(roots);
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
