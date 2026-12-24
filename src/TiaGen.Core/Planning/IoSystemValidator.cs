using System;
using System.Collections.Generic;
using TiaGen.Core.Manifest;
using static TiaGen.Core.Planning.PlanningHelpers;

namespace TiaGen.Core.Planning
{
    /// <summary>PROFINET IO-Systems and their IO-Device links.</summary>
    internal static class IoSystemValidator
    {
        public static void Validate(
            PlanOutcome outcome,
            List<IoSystemSpec> ioSystems,
            HashSet<string> deviceNames,
            HashSet<string> subnetNames,
            bool hasAmlImport)
        {
            if (ioSystems == null || ioSystems.Count == 0) return;

            var seenIoSys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ioSystems.Count; i++)
            {
                var io = ioSystems[i];
                string jPath = $"$.hardware.ioSystems[{i}]";

                if (string.IsNullOrWhiteSpace(io.Name))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_NAME", "PROFINET IoSystem name is required.", jPath + ".name");
                }
                else if (!seenIoSys.Add(io.Name))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DUP", $"Duplicate PROFINET IoSystem name: '{io.Name}'.", jPath + ".name");
                }

                if (!string.IsNullOrWhiteSpace(io.Subnet) && !subnetNames.Contains(io.Subnet) && !hasAmlImport)
                {
                    AddError(outcome, "PLAN_HW_IOSYS_SUBNET",
                        $"IoSystem '{io.Name}' references undefined subnet '{io.Subnet}'.",
                        jPath + ".subnet");
                }

                if (string.IsNullOrWhiteSpace(io.ControllerDevice))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_CTRL",
                        $"IoSystem '{io.Name}' requires controllerDevice.",
                        jPath + ".controllerDevice");
                }
                else if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(io.ControllerDevice))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_CTRL_REF",
                        $"IoSystem '{io.Name}' controllerDevice '{io.ControllerDevice}' not found in hardware.devices.",
                        jPath + ".controllerDevice");
                }

                ValidateIoDeviceLinks(outcome, io, jPath, deviceNames, hasAmlImport);
            }
        }

        private static void ValidateIoDeviceLinks(
            PlanOutcome outcome,
            IoSystemSpec io,
            string jPath,
            HashSet<string> deviceNames,
            bool hasAmlImport)
        {
            var seenIoDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var link in io.IoDevices ?? new List<IoDeviceLinkSpec>())
            {
                if (string.IsNullOrWhiteSpace(link.Device))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DEV",
                        $"IoSystem '{io.Name}' contains an ioDevice entry with empty device name.",
                        jPath + ".ioDevices");
                    continue;
                }

                if (string.Equals(link.Device, io.ControllerDevice, StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_SELF",
                        $"IoSystem '{io.Name}' cannot attach controller '{link.Device}' as its own IO-Device.",
                        jPath + ".ioDevices");
                }

                if (!seenIoDevices.Add(link.Device))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DEV_DUP",
                        $"Duplicate IO-Device '{link.Device}' in IoSystem '{io.Name}'.",
                        jPath + ".ioDevices");
                }

                if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(link.Device))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DEV_REF",
                        $"IoSystem '{io.Name}' references unknown IO-Device '{link.Device}'.",
                        jPath + ".ioDevices");
                }

                if (link.DeviceNumber.HasValue && (link.DeviceNumber.Value < 1 || link.DeviceNumber.Value > 65535))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DEVNUM",
                        $"Invalid PROFINET deviceNumber {link.DeviceNumber.Value} for '{link.Device}' (expected 1..65535).",
                        jPath + ".ioDevices");
                }
            }
        }
    }
}
