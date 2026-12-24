namespace TiaGen.Core.Manifest
{
    public sealed class HmiLibraryImportSpec
    {
        /// <summary>Library alias declared in $.libraries or "ProjectLibrary".</summary>
        public string Library { get; set; }
        /// <summary>MasterCopy | Type</summary>
        public string SourceKind { get; set; } = "MasterCopy";
        /// <summary>Slash-separated path inside library MasterCopies or Types.</summary>
        public string Path { get; set; }
        public string Version { get; set; } = "latest";
        /// <summary>TagTable | Tag | Screen | Template | Popup | Script</summary>
        public string TargetKind { get; set; } = "Screen";
        /// <summary>Optional subfolder path inside HMI (e.g. "01_Process/Motors").</summary>
        public string TargetFolder { get; set; }
        /// <summary>Optional rename after instantiation (MasterCopy items).</summary>
        public string TargetName { get; set; }
        /// <summary>Replace | Skip | Fail</summary>
        public string IfExists { get; set; } = "Replace";
    }
}
