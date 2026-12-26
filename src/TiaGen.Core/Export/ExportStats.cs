namespace TiaGen.Core.Export
{
    public sealed class ExportStats
    {
        public int MatchedDevices { get; set; }
        public int ExportedTagTables { get; set; }
        public int ExportedTags { get; set; }
        public int ExportedTypes { get; set; }
        public int ExportedBlocks { get; set; }
        public int ExportedTechnologyObjects { get; set; }
        public int ExportedHmiTagTables { get; set; }
        public int ExportedHmiTags { get; set; }
        public int ExportedHmiConnections { get; set; }
        public int ExportedHmiScreens { get; set; }
        public int ExportedHmiScripts { get; set; }
        public int ExportedHmiTextLists { get; set; }
        public int ExportedHmiAlarms { get; set; }
        public int ExportedDriveObjects { get; set; }
        public int ExportedDriveParameters { get; set; }
        public int ExportedGraphics { get; set; }
        public int SkippedCount { get; set; }
    }
}
