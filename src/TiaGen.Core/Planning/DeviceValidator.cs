using System;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>Hardware devices: names, groups, sources, subnet references, security, slots and IO addresses.</summary>
    internal static class DeviceValidator
    {
        private static readonly HashSet<string> AccessLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "FullAccess", "FullAccessIncludingFailsafe", "ReadAccess", "HMIAccess", "NoAccess"
        };

        private static readonly HashSet<string> MasterSecretModes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Protect", "Unprotect", "Skip"
        };

        /// <summary>Returns the set of valid device names.</summary>
        public static HashSet<string> Validate(
            PlanOutcome outcome,
            IEnumerable<DeviceSpec> devices,
            HashSet<string> libraryAliases,
            HashSet<string> subnetNames,
            bool hasAmlImport)
        {
            var deviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var dev in devices ?? new List<DeviceSpec>())
            {
                if (string.IsNullOrWhiteSpace(dev.Name) || !ValidTiaNameRegex.IsMatch(dev.Name))
                {
                    AddError(outcome, "PLAN_HW_DEV_NAME", $"Invalid device name: '{dev.Name}'.", "$.hardware.devices");
                }
                else if (!deviceNames.Add(dev.Name))
                {
                    AddError(outcome, "PLAN_HW_DEV_DUP", $"Duplicate device name: '{dev.Name}'.", "$.hardware.devices");
                }

                if (!string.IsNullOrWhiteSpace(dev.Group))
                {
                    var segments = dev.Group.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
                    if (segments.Length == 0 || segments.Any(seg => !ValidTiaNameRegex.IsMatch(seg.Trim())))
                    {
                        AddError(outcome, "PLAN_HW_DEV_GROUP",
                            $"Invalid device group path '{dev.Group}' on device '{dev.Name}'.",
                            $"$.hardware.devices[{dev.Name}].group");
                    }
                }

                bool hasTypeId = !string.IsNullOrWhiteSpace(dev.TypeIdentifier);
                bool hasMasterCopy = dev.FromMasterCopy != null;
                if (!hasTypeId && !hasMasterCopy && !hasAmlImport)
                {
                    AddError(outcome, "PLAN_HW_TYPEID",
                        $"Device '{dev.Name}' must specify either typeIdentifier or fromMasterCopy.",
                        $"$.hardware.devices[{dev.Name}]");
                }
                else if (hasMasterCopy)
                {
                    if (string.IsNullOrWhiteSpace(dev.FromMasterCopy.Library) || !libraryAliases.Contains(dev.FromMasterCopy.Library))
                    {
                        AddError(outcome, "PLAN_HW_LIB_REF",
                            $"Device '{dev.Name}' references unknown library alias '{dev.FromMasterCopy.Library}'.",
                            $"$.hardware.devices[{dev.Name}].fromMasterCopy.library");
                    }
                    if (string.IsNullOrWhiteSpace(dev.FromMasterCopy.Path))
                    {
                        AddError(outcome, "PLAN_HW_LIB_PATH",
                            $"Device '{dev.Name}' fromMasterCopy.path is required.",
                            $"$.hardware.devices[{dev.Name}].fromMasterCopy.path");
                    }
                }

                if (dev.Ip != null && !string.IsNullOrWhiteSpace(dev.Ip.Subnet) && !subnetNames.Contains(dev.Ip.Subnet) && !hasAmlImport)
                {
                    AddError(outcome, "PLAN_HW_SUBNET_REF",
                        $"Device '{dev.Name}' references undefined subnet '{dev.Ip.Subnet}'.",
                        $"$.hardware.devices[{dev.Name}].ip.subnet");
                }

                if (dev.Security != null)
                {
                    ValidateDeviceSecurity(outcome, dev);
                }

                ValidateModules(outcome, dev);
            }

            return deviceNames;
        }

        private static void ValidateModules(PlanOutcome outcome, DeviceSpec dev)
        {
            var usedSlots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var inputRanges = new List<(int start, int end, string module)>();
            var outputRanges = new List<(int start, int end, string module)>();

            foreach (var mod in dev.Modules ?? new List<ModuleSpec>())
            {
                string slotParent = string.IsNullOrWhiteSpace(mod.Parent) ? "Rack" : mod.Parent.Trim();
                if (!usedSlots.Add($"{slotParent}:{mod.Slot}"))
                {
                    AddError(outcome, "PLAN_HW_SLOT_CONFLICT",
                        $"Duplicate slot {mod.Slot} (parent '{slotParent}') on device '{dev.Name}' (module '{mod.Name}').",
                        $"$.hardware.devices[{dev.Name}].modules");
                }

                if (mod.StartAddressIn.HasValue)
                {
                    int len = Math.Max(1, mod.ByteLengthIn ?? 2);
                    inputRanges.Add((mod.StartAddressIn.Value, mod.StartAddressIn.Value + len - 1, mod.Name));
                }
                if (mod.StartAddressOut.HasValue)
                {
                    int len = Math.Max(1, mod.ByteLengthOut ?? 2);
                    outputRanges.Add((mod.StartAddressOut.Value, mod.StartAddressOut.Value + len - 1, mod.Name));
                }
            }

            CheckAddressOverlaps(outcome, dev.Name, "Input", inputRanges);
            CheckAddressOverlaps(outcome, dev.Name, "Output", outputRanges);
        }

        private static void ValidateDeviceSecurity(PlanOutcome outcome, DeviceSpec dev)
        {
            var sec = dev.Security;
            string access = sec.AccessLevel ?? "FullAccess";
            if (!AccessLevels.Contains(access))
            {
                AddError(outcome, "PLAN_HW_SEC_LEVEL",
                    $"Device '{dev.Name}' uses unknown accessLevel '{access}'. Allowed: {string.Join(", ", AccessLevels)}.",
                    $"$.hardware.devices[{dev.Name}].security.accessLevel");
                return;
            }

            if (!string.IsNullOrWhiteSpace(sec.MasterSecretMode) && !MasterSecretModes.Contains(sec.MasterSecretMode))
            {
                AddError(outcome, "PLAN_HW_MASTER_SECRET_MODE",
                    $"Device '{dev.Name}' uses unknown masterSecretMode '{sec.MasterSecretMode}'. Allowed: {string.Join(", ", MasterSecretModes)}.",
                    $"$.hardware.devices[{dev.Name}].security.masterSecretMode");
            }

            bool isOpenAccess =
                string.Equals(access, "FullAccess", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(access, "FullAccessIncludingFailsafe", StringComparison.OrdinalIgnoreCase);

            if (!isOpenAccess && string.IsNullOrWhiteSpace(sec.FullAccessPassword))
            {
                AddError(outcome, "PLAN_HW_SEC_PWD",
                    $"Device '{dev.Name}' uses accessLevel '{access}', which requires a non-empty fullAccessPassword in TIA Portal V17-V20.",
                    $"$.hardware.devices[{dev.Name}].security.fullAccessPassword");
            }

            if (string.Equals(sec.MasterSecretMode, "Protect", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(sec.MasterSecretPassword))
            {
                AddError(outcome, "PLAN_HW_MASTER_SECRET_PWD",
                    $"Device '{dev.Name}' uses masterSecretMode 'Protect', which requires a non-empty masterSecretPassword.",
                    $"$.hardware.devices[{dev.Name}].security.masterSecretPassword");
            }
        }

        private static void CheckAddressOverlaps(
            PlanOutcome outcome,
            string deviceName,
            string direction,
            List<(int start, int end, string module)> ranges)
        {
            var sorted = ranges.OrderBy(r => r.start).ToList();
            for (int i = 1; i < sorted.Count; i++)
            {
                var prev = sorted[i - 1];
                var curr = sorted[i];
                if (curr.start <= prev.end)
                {
                    AddError(outcome, "PLAN_HW_IO_OVERLAP",
                        $"Overlapping {direction} IO address on '{deviceName}': '{prev.module}' ({prev.start}..{prev.end}) overlaps '{curr.module}' ({curr.start}..{curr.end}).",
                        $"$.hardware.devices[{deviceName}].modules");
                }
            }
        }
    }
}
