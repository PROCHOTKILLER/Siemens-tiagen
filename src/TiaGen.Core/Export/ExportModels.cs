using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Export
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ExportFormat
    {
        Raw,
        Ai,
        Both
    }

    [JsonConverter(typeof(StringEnumConverter))]
    public enum TopologyDepth
    {
        Summary,
        Tree
    }

    public sealed class ExportRequest
    {
        public string ProjectPath { get; set; }
        public string OutputDirectory { get; set; }
        public bool AttachRunning { get; set; }
        public ExportFormat Format { get; set; } = ExportFormat.Both;

        // Device selection filters (empty = match all)
        public List<string> DevicePatterns { get; set; } = new List<string>();
        public List<string> GroupPatterns { get; set; } = new List<string>();
        /// <summary>PLC | HMI | VFD | IO | Other</summary>
        public List<string> Roles { get; set; } = new List<string>();

        // Scope flags (PLC + Hardware + HMI + VFD)
        public bool AllScopes { get; set; }
        public bool ExportHardware { get; set; }
        public bool ExportPlcTags { get; set; }
        public bool ExportPlcTypes { get; set; }
        public bool ExportProgramBlocks { get; set; }
        public bool ExportTechnologyObjects { get; set; }

        // HMI scopes (WinCC Comfort/Advanced HmiTarget)
        public bool ExportHmiTags { get; set; }
        public bool ExportHmiConnections { get; set; }
        public bool ExportHmiScreens { get; set; }
        public bool ExportHmiScripts { get; set; }
        public bool ExportHmiTextLists { get; set; }
        public bool ExportHmiAlarms { get; set; }

        // CAx / AutomationML (.aml) export
        public bool ExportCax { get; set; }

        // VFD / SINAMICS Startdrive scopes
        public bool ExportDriveParams { get; set; }
        public bool IncludeReadOnlyDriveParams { get; set; }

        // Fine-grained PLC block filters & behavior
        public List<string> BlockGroupPatterns { get; set; } = new List<string>();
        public List<string> BlockPatterns { get; set; } = new List<string>();
        public bool IncludeSystemBlocks { get; set; }
        public bool CompileBeforeExport { get; set; }
    }

    public sealed class ProjectTopologyReport
    {
        public string ProjectName { get; set; }
        public string ProjectPath { get; set; }
        public TopologyDepth Depth { get; set; }
        public List<SubnetTopologyInfo> Subnets { get; set; } = new List<SubnetTopologyInfo>();
        public List<IoSystemTopologyInfo> IoSystems { get; set; } = new List<IoSystemTopologyInfo>();
        public List<DeviceTopologyInfo> Devices { get; set; } = new List<DeviceTopologyInfo>();
    }

    public sealed class SubnetTopologyInfo
    {
        public string Name { get; set; }
        public string Type { get; set; }
        public List<string> IoSystems { get; set; } = new List<string>();
    }

    public sealed class IoSystemTopologyInfo
    {
        public string Name { get; set; }
        public string Subnet { get; set; }
        public string ControllerDevice { get; set; }
        public List<string> IoDevices { get; set; } = new List<string>();
    }

    public sealed class IoAddressInfo
    {
        public string ModuleName { get; set; }
        public int Slot { get; set; }
        public string IoType { get; set; }
        public int StartAddress { get; set; }
        public int LengthBits { get; set; }
    }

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
        // Populated when Depth == TopologyDepth.Tree
        public List<BlockRefInfo> Blocks { get; set; }
        public List<string> Types { get; set; }
        public List<string> TechnologyObjects { get; set; }
    }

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

    public sealed class VfdTopologySummary
    {
        public int DriveObjectsCount { get; set; }
        public int TelegramsCount { get; set; }
        public List<string> DriveObjects { get; set; } = new List<string>();
        public List<string> Telegrams { get; set; } = new List<string>();
    }

    public sealed class FolderCountInfo
    {
        public string Path { get; set; }
        public int Count { get; set; }
    }

    public sealed class TagTableCountInfo
    {
        public string Name { get; set; }
        public string Group { get; set; }
        public int TagCount { get; set; }
        public int ConstantCount { get; set; }
    }

    public sealed class BlockRefInfo
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public string Language { get; set; }
        public int Number { get; set; }
    }

    public sealed class ExportSkippedItem
    {
        public string Device { get; set; }
        public string Scope { get; set; }
        public string Item { get; set; }
        public string Reason { get; set; }
    }

    public sealed class ExportedDeviceSummary
    {
        public string Name { get; set; }
        public string Group { get; set; }
        public string Role { get; set; }
        public string Ip { get; set; }
        public CompilerSummary PreExportCompile { get; set; }
        public List<string> Files { get; set; } = new List<string>();
        public List<string> Notes { get; set; } = new List<string>();
    }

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
        public int SkippedCount { get; set; }
    }

    public sealed class ExportIndexReport
    {
        public string ToolVersion { get; set; } = "1.1.0";
        public string ExportedAtUtc { get; set; } = DateTime.UtcNow.ToString("o");
        public string ProjectName { get; set; }
        public string ProjectPath { get; set; }
        public string OutputDirectory { get; set; }
        public ExportFormat Format { get; set; }
        public Dictionary<string, object> Filters { get; set; } = new Dictionary<string, object>();
        public List<string> Scopes { get; set; } = new List<string>();
        public string HardwareFile { get; set; }
        public string CaxFile { get; set; }
        public string CaxLogFile { get; set; }
        public List<ExportedDeviceSummary> Devices { get; set; } = new List<ExportedDeviceSummary>();
        public List<ExportSkippedItem> Skipped { get; set; } = new List<ExportSkippedItem>();
        public ExportStats Stats { get; set; } = new ExportStats();
    }
}
