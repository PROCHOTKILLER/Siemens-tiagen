namespace TiaGen.Core.Manifest
{
    public sealed class LibraryImportSpec
    {
        /// <summary>Library alias declared in $.libraries or "ProjectLibrary".</summary>
        public string Library { get; set; }
        /// <summary>MasterCopy | Type</summary>
        public string SourceKind { get; set; } = "MasterCopy";
        /// <summary>Slash-separated path inside library MasterCopies or Types (e.g. "01_Drives/FB_DriveControl").</summary>
        public string Path { get; set; }
        public string Version { get; set; } = "latest";
        /// <summary>Udt | TagTable | BlockGroup | Block</summary>
        public string TargetKind { get; set; } = "Block";
        /// <summary>Optional target folder path inside PLC (e.g. "01_Equipment/Drives").</summary>
        public string TargetGroup { get; set; }
        /// <summary>Optional rename after instantiation (applies to MasterCopy items).</summary>
        public string TargetName { get; set; }
        /// <summary>Replace | Skip | Fail</summary>
        public string IfExists { get; set; } = "Replace";
    }
}
