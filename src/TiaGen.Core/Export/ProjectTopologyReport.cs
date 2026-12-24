using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class ProjectTopologyReport
    {
        public string ProjectName { get; set; }
        public string ProjectPath { get; set; }
        public TopologyDepth Depth { get; set; }
        public List<SubnetTopologyInfo> Subnets { get; set; } = new List<SubnetTopologyInfo>();
        public List<IoSystemTopologyInfo> IoSystems { get; set; } = new List<IoSystemTopologyInfo>();
        public List<DeviceTopologyInfo> Devices { get; set; } = new List<DeviceTopologyInfo>();
    }
}
