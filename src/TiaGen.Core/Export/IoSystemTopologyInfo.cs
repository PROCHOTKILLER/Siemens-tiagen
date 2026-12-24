using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class IoSystemTopologyInfo
    {
        public string Name { get; set; }
        public string Subnet { get; set; }
        public string ControllerDevice { get; set; }
        public List<string> IoDevices { get; set; } = new List<string>();
    }
}
