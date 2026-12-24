using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class IoSystemSpec
    {
        /// <summary>PROFINET IO-System name (e.g. "PROFINET IO-System").</summary>
        public string Name { get; set; }
        /// <summary>Optional Ethernet subnet name declared in $.hardware.subnets.</summary>
        public string Subnet { get; set; }
        /// <summary>Controller PLC device name (must expose an IoController interface).</summary>
        public string ControllerDevice { get; set; }
        /// <summary>IO-Devices to attach to this PROFINET IO-System.</summary>
        public List<IoDeviceLinkSpec> IoDevices { get; set; } = new List<IoDeviceLinkSpec>();
    }
}
