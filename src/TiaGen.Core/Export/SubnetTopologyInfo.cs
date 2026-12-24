using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class SubnetTopologyInfo
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public List<string> IoSystems { get; set; } = new List<string>();
    }
}
