using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class PlcTopologySummary
    {
        public int TotalBlocks { get; set; }
        public int TotalTypes { get; set; }
        public int TotalTagTables { get; set; }
        public int TotalTags { get; set; }
        public int TechnologyObjectsCount { get; set; }
        public List<FolderCountInfo> BlockGroups { get; set; } = new List<FolderCountInfo>();
        public List<FolderCountInfo> TypeGroups { get; set; } = new List<FolderCountInfo>();
        public List<TagTableCountInfo> TagTables { get; set; } = new List<TagTableCountInfo>();
        /// <summary>Names of the software units. The counts and names above and below do not cover their content.</summary>
        public List<string> SoftwareUnits { get; set; } = new List<string>();
        // Populated when Depth == TopologyDepth.Tree
        public List<BlockRefInfo> Blocks { get; set; }
        public List<string> Types { get; set; }
        public List<string> TechnologyObjects { get; set; }
    }
}
