using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HardwareOptions
    {
        /// <summary>OpennessApi | Aml</summary>
        public string Strategy { get; set; } = "OpennessApi";
        /// <summary>Path to CAx / AutomationML (.aml) hardware topology file to import before OpennessApi overlays.</summary>
        public string AmlImportFile { get; set; }
        /// <summary>OverwriteTiaDevice | RetainTiaDevice | MoveToParkingLot</summary>
        public string AmlImportOptions { get; set; } = "OverwriteTiaDevice";
        public List<SubnetSpec> Subnets { get; set; } = new List<SubnetSpec>();
        public List<DeviceSpec> Devices { get; set; } = new List<DeviceSpec>();
        public List<IoSystemSpec> IoSystems { get; set; } = new List<IoSystemSpec>();
    }
}
