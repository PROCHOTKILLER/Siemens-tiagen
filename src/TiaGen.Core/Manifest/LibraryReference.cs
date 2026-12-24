namespace TiaGen.Core.Manifest
{
    public sealed class LibraryReference
    {
        /// <summary>Logical alias referenced by devices/plc imports (e.g. "StdLib"). Reserved: "ProjectLibrary".</summary>
        public string Alias { get; set; }
        /// <summary>Path to global library file (e.g. D:\Libraries\StdLib\StdLib.al17).</summary>
        public string Path { get; set; }
        /// <summary>ReadOnly | ReadWrite</summary>
        public string OpenMode { get; set; } = "ReadOnly";
    }
}
