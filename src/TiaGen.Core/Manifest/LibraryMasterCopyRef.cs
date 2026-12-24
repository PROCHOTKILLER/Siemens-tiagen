namespace TiaGen.Core.Manifest
{
    public sealed class LibraryMasterCopyRef
    {
        /// <summary>Library alias declared in $.libraries or "ProjectLibrary".</summary>
        public string Library { get; set; }
        /// <summary>Slash-separated path inside MasterCopies (e.g. "Hardware/PLC_1511_Standard").</summary>
        public string Path { get; set; }
    }
}
