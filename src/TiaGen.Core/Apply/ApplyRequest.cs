using System.Collections.Generic;

namespace TiaGen.Core.Apply
{
    public sealed class ApplyRequest
    {
        public string ProjectPath { get; set; }
        public string DeviceName { get; set; }
        public string PatchFile { get; set; }
        public List<string> SourceFiles { get; set; } = new List<string>();
        public string TargetGroup { get; set; }
        public List<string> CliTags { get; set; } = new List<string>();
        public List<string> CliStartValues { get; set; } = new List<string>();
        public List<string> DeleteBlocks { get; set; } = new List<string>();

        public bool BackupEnabled { get; set; } = true;
        public string BackupPath { get; set; }
        public bool Compile { get; set; } = true;
        public bool Save { get; set; } = true;
        public bool SaveOnCompileError { get; set; } = false;
        public bool AllowProtected { get; set; } = false;
        public bool AllowSafety { get; set; } = false;
        public bool AttachRunning { get; set; } = false;
        public bool ForceUi { get; set; } = false;
        public bool DryRun { get; set; } = false;
        public int? TimeoutSeconds { get; set; }
        public int TiaMajorVersion { get; set; } = 17;
    }
}
