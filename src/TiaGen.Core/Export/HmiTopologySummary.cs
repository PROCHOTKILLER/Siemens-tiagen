using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class HmiTopologySummary
    {
        public string RuntimeType { get; set; }
        public int? ScreensCount { get; set; }
        public int? TemplatesCount { get; set; }
        public int? PopupsCount { get; set; }
        public int? TagTablesCount { get; set; }
        public int? ConnectionsCount { get; set; }
        public int? ScriptsCount { get; set; }
        public int? TextListsCount { get; set; }
        public int? AlarmsCount { get; set; }
        // Populated when Depth == TopologyDepth.Tree
        public List<string> Screens { get; set; }
        public List<string> TagTables { get; set; }
        public List<string> Connections { get; set; }
        public List<string> Scripts { get; set; }
    }
}
