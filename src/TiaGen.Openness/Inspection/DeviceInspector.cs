using System;
using System.Collections.Generic;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using TiaGen.Openness.Executors;

namespace TiaGen.Openness.Inspection
{
    /// <summary>Module slot resolution and device role classification.</summary>
    internal static class DeviceInspector
    {
        public static Dictionary<DeviceItem, DeviceItem> BuildDeviceItemParentMap(Device device)
        {
            var map = new Dictionary<DeviceItem, DeviceItem>();
            var stack = new Stack<DeviceItem>();
            foreach (DeviceItem root in device.DeviceItems)
                stack.Push(root);

            while (stack.Count > 0)
            {
                DeviceItem curr = stack.Pop();
                foreach (DeviceItem child in curr.DeviceItems)
                {
                    map[child] = curr;
                    stack.Push(child);
                }
            }
            return map;
        }

        public static void ResolveRackModuleAndSlot(
            DeviceItem item,
            Dictionary<DeviceItem, DeviceItem> parentMap,
            out string moduleName,
            out int slot)
        {
            // [ALGORITHM AND MATH] If item itself has a catalog TypeIdentifier (e.g. direct module), use it;
            // otherwise climb up to the enclosing module that has a TypeIdentifier (excluding Rail_0 at slot 0).
            DeviceItem curr = item;
            while (curr != null)
            {
                if (!string.IsNullOrWhiteSpace(curr.TypeIdentifier) && curr.PositionNumber > 0)
                {
                    moduleName = curr.Name;
                    slot = curr.PositionNumber;
                    return;
                }
                if (!parentMap.TryGetValue(curr, out curr))
                    break;
            }

            moduleName = item.Name;
            slot = item.PositionNumber;
        }

        public static string ClassifyDeviceRole(
            Device device,
            PlcSoftware plcSoftware,
            object hmiSoftware,
            bool hasDriveObject,
            bool hasIoConnector)
        {
            if (plcSoftware != null) return "PLC";
            if (hmiSoftware != null) return "HMI";
            if (hasDriveObject) return "VFD";

            var allIds = new List<string> { device.TypeIdentifier ?? string.Empty };
            foreach (DeviceItem item in HardwareExecutor.EnumerateAllDeviceItems(device))
            {
                if (!string.IsNullOrWhiteSpace(item.TypeIdentifier))
                    allIds.Add(item.TypeIdentifier);
            }
            string combined = string.Join(" ", allIds);

            if (ContainsAny(combined, "Sinamics", "Drive", "G120", "S120", "S210", "G110", "G130", "G150", "6SL3"))
                return "VFD";
            if (ContainsAny(combined, "HMI", "WinCC", "Comfort", "Unified", "6AV2", "6AV6", "6AV7"))
                return "HMI";
            if (ContainsAny(combined, "S71500", "S71200", "S7300", "S7400", "ET200SP.CPU"))
                return "PLC";
            if (hasIoConnector || ContainsAny(combined, "ET200", "IM155", "IM153", "6ES7 155", "6ES7 153", "6ES7 151", "GSD:"))
                return "IO";

            return "Other";
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            if (string.IsNullOrEmpty(haystack)) return false;
            foreach (string n in needles)
            {
                if (haystack.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
