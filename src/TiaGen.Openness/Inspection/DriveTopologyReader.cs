using System.Collections.Generic;
using Siemens.Engineering.HW;
using Siemens.Engineering.MC.Drives;
using Siemens.Engineering.MC.Drives.DFI;

namespace TiaGen.Openness.Inspection
{
    internal static class DriveTopologyReader
    {
        public static void TryDetectDriveObjects(
            DeviceItem item,
            DiscoveredDevice disc,
            ref bool hasDriveObject,
            List<string> driveNames,
            List<string> telegramSummaries)
        {
            try
            {
                DriveObjectContainer container = item.GetService<DriveObjectContainer>();
                if (container == null) return;

                hasDriveObject = true;
                disc.DriveContainers.Add(container);

                int idx = driveNames.Count + 1;
                foreach (DriveObject drv in container.DriveObjects)
                {
                    string drvName = ResolveDriveObjectName(drv, item.Name, idx++);
                    driveNames.Add(drvName);

                    try
                    {
                        foreach (Telegram tg in drv.Telegrams)
                        {
                            telegramSummaries.Add($"{drvName}: #{tg.TelegramNumber} ({tg.Type})");
                        }
                    }
                    catch
                    {
                        // [ERROR HANDLING AND EDGE CASES] Ignore optional telegram access errors
                    }
                }
            }
            catch
            {
                // [ERROR HANDLING AND EDGE CASES] Startdrive option not installed or item has no DriveObjectContainer service
            }
        }

        public static string ResolveDriveObjectName(DriveObject drv, string fallbackOwnerName, int index)
        {
            string attrName = ProjectTopologyService.TryGetAttributeString(drv, "Name");
            if (!string.IsNullOrWhiteSpace(attrName))
                return attrName;

            try
            {
                DriveFunctionInterface dfi = drv.GetService<DriveFunctionInterface>();
                string typeName = dfi?.DriveObjectFunctions?.DriveObjectTypeHandler?.CurrentDriveObjectType?.Name;
                if (!string.IsNullOrWhiteSpace(typeName))
                    return !string.IsNullOrWhiteSpace(fallbackOwnerName) ? $"{fallbackOwnerName} ({typeName})" : typeName;
            }
            catch
            {
                // [ERROR HANDLING AND EDGE CASES] Ignore if DFI service is unavailable
            }

            return !string.IsNullOrWhiteSpace(fallbackOwnerName)
                ? $"{fallbackOwnerName}_DO{index}"
                : $"DriveObject_{index}";
        }
    }
}
