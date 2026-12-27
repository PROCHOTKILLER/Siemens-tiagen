using System;
using System.Collections.Generic;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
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
                    AddError(outcome, "PLAN_HW_IOSYS_NAME", CoreText.IoSystem_NameRequired, jPath + ".name");
                }
                else if (!seenIoSys.Add(io.Name))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DUP", TextFormat.Format(CoreText.IoSystem_DuplicateName, io.Name), jPath + ".name");
                }

                if (!string.IsNullOrWhiteSpace(io.Subnet) && !subnetNames.Contains(io.Subnet) && !hasAmlImport)
                {
                    AddError(outcome, "PLAN_HW_IOSYS_SUBNET",
                        TextFormat.Format(CoreText.IoSystem_UndefinedSubnet, io.Name, io.Subnet),
                        jPath + ".subnet");
                }

                if (string.IsNullOrWhiteSpace(io.ControllerDevice))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_CTRL",
                        TextFormat.Format(CoreText.IoSystem_ControllerRequired, io.Name),
                        jPath + ".controllerDevice");
                }
                else if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(io.ControllerDevice))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_CTRL_REF",
                        TextFormat.Format(CoreText.IoSystem_ControllerNotFound, io.Name, io.ControllerDevice),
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
                        TextFormat.Format(CoreText.IoSystem_EmptyDeviceName, io.Name),
                        jPath + ".ioDevices");
                    continue;
                }

                if (string.Equals(link.Device, io.ControllerDevice, StringComparison.OrdinalIgnoreCase))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_SELF",
                        TextFormat.Format(CoreText.IoSystem_ControllerAsDevice, io.Name, link.Device),
                        jPath + ".ioDevices");
                }

                if (!seenIoDevices.Add(link.Device))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DEV_DUP",
                        TextFormat.Format(CoreText.IoSystem_DuplicateDevice, link.Device, io.Name),
                        jPath + ".ioDevices");
                }

                if (!hasAmlImport && deviceNames.Count > 0 && !deviceNames.Contains(link.Device))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DEV_REF",
                        TextFormat.Format(CoreText.IoSystem_UnknownDevice, io.Name, link.Device),
                        jPath + ".ioDevices");
                }

                if (link.DeviceNumber.HasValue && (link.DeviceNumber.Value < 1 || link.DeviceNumber.Value > 65535))
                {
                    AddError(outcome, "PLAN_HW_IOSYS_DEVNUM",
                        TextFormat.Format(CoreText.IoSystem_DeviceNumber, link.DeviceNumber.Value, link.Device),
                        jPath + ".ioDevices");
                }
            }
        }
    }
}
