using System.Collections.Generic;
using TiaGen.Core.Export;

namespace TiaGen.Openness.Inspection
{
    public sealed class TopologySnapshot
    {
        public ProjectTopologyReport Report { get; set; }
        public List<DiscoveredDevice> Devices { get; set; } = new List<DiscoveredDevice>();
    }
}
