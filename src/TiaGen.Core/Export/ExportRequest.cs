using System.Collections.Generic;

namespace TiaGen.Core.Export
{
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

        // Project graphics (project level, not tied to a device)
        public bool ExportGraphics { get; set; }

        // VFD / SINAMICS Startdrive scopes
        public bool ExportDriveParams { get; set; }
        public bool IncludeReadOnlyDriveParams { get; set; }

        // Fine-grained PLC block filters & behavior
        public List<string> BlockGroupPatterns { get; set; } = new List<string>();
        public List<string> BlockPatterns { get; set; } = new List<string>();
        public bool IncludeSystemBlocks { get; set; }
        public bool CompileBeforeExport { get; set; }
    }
}
