using System;
using System.Collections.Generic;
using TiaGen.Core.Localization;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Export
{
    /// <summary>Reports PLC software units, whose content TiaGen does not read.</summary>
    /// <remarks>
    /// [WARNINGS AND CONSEQUENCES] A software unit has its own blocks, types and tag tables, which are not part of the
    /// folders of the PLC. Without the warning a result that lacks them looks complete.
    /// </remarks>
    public static class SoftwareUnitWarnings
    {
        public const string Code = "PLC_SOFTWARE_UNITS_NOT_READ";

        public static void Add(IEnumerable<DeviceTopologyInfo> devices, List<DiagnosticIssue> warnings)
        {
            if (devices == null) throw new ArgumentNullException(nameof(devices));

            foreach (DeviceTopologyInfo device in devices)
            {
                if (device.Plc != null) Add(device.Name, device.Plc.SoftwareUnits, warnings);
            }
        }

        public static void Add(string deviceName, IReadOnlyCollection<string> units, List<DiagnosticIssue> warnings)
        {
            if (units == null || units.Count == 0) return;

            warnings.AddWarning(Code,
                TextFormat.Format(OpennessText.Plc_SoftwareUnitsNotRead, deviceName, units.Count, string.Join(", ", units)));
        }
    }
}
