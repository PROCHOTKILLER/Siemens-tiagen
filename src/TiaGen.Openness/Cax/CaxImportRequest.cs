namespace TiaGen.Openness.Cax
{
    /// <summary>Input of 'cax import'.</summary>
    public sealed class CaxImportRequest
    {
        public string ProjectPath { get; set; }
        public string AmlPath { get; set; }
        public string ImportOption { get; set; } = "OverwriteTiaDevice";
        public bool BackupEnabled { get; set; } = true;

        /// <summary>Backup file, or null for a time-stamped file next to the project folder.</summary>
        public string BackupPath { get; set; }

        public bool Save { get; set; } = true;
        public bool AttachRunning { get; set; }
    }
}
