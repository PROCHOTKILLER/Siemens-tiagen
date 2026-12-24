using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class DeviceTopologyInfo
    {
        public string Name { get; set; }
        public string Group { get; set; } = string.Empty;
        /// <summary>PLC | HMI | VFD | IO | Other</summary>
        public string Role { get; set; } = "Other";
        public string TypeIdentifier { get; set; }
        public string Ip { get; set; }
        public string SubnetMask { get; set; }
        public string Subnet { get; set; }
        public string IoSystem { get; set; }
        public string IoController { get; set; }
        public int ModulesCount { get; set; }
        public List<IoAddressInfo> IoAddresses { get; set; } = new List<IoAddressInfo>();
        public PlcTopologySummary Plc { get; set; }
        public HmiTopologySummary Hmi { get; set; }
        public VfdTopologySummary Vfd { get; set; }
    }
}
