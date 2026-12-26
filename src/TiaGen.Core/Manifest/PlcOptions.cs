using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class PlcOptions
    {
        public string TargetDevice { get; set; }
        /// <summary>When true (default), compiles this PLC station after applying the manifest.</summary>
        public bool Compile { get; set; } = true;
        public bool CleanupExternalSources { get; set; } = true;
        public List<LibraryImportSpec> LibraryImports { get; set; } = new List<LibraryImportSpec>();
        /// <summary>Tag tables imported from SimaticML; runs before <see cref="TagTables"/>.</summary>
        public List<TagTableImportSpec> TagTableImports { get; set; } = new List<TagTableImportSpec>();
        public List<TagTableSpec> TagTables { get; set; } = new List<TagTableSpec>();
        public List<ExternalSourceSpec> Sources { get; set; } = new List<ExternalSourceSpec>();
        public List<InstanceDbSpec> InstanceDbs { get; set; } = new List<InstanceDbSpec>();
        public List<TechnologyObjectSpec> TechnologyObjects { get; set; } = new List<TechnologyObjectSpec>();
        public List<StartValueOverrideSpec> StartValueOverrides { get; set; } = new List<StartValueOverrideSpec>();
    }
}
