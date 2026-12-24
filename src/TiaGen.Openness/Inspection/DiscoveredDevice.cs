using System.Collections.Generic;
using Siemens.Engineering.HW;
using Siemens.Engineering.MC.Drives;
using Siemens.Engineering.SW;
using TiaGen.Core.Export;

namespace TiaGen.Openness.Inspection
{
    public sealed class DiscoveredDevice
    {
        public Device Device { get; set; }
        public string GroupPath { get; set; } = string.Empty;
        public DeviceTopologyInfo Info { get; set; }
        public PlcSoftware PlcSoftware { get; set; }
        public object HmiSoftware { get; set; }
        public List<DriveObjectContainer> DriveContainers { get; set; } = new List<DriveObjectContainer>();
    }
}
