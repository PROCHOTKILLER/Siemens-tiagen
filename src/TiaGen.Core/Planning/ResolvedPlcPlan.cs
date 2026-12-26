using System.Collections.Generic;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Planning
{
    public sealed class ResolvedPlcPlan
    {
        public string TargetDevice { get; set; }
        public PlcOptions Options { get; set; }
        public List<LibraryImportSpec> ResolvedLibraryImports { get; set; } = new List<LibraryImportSpec>();
        public List<ResolvedTagTableImport> ResolvedTagTableImports { get; set; } = new List<ResolvedTagTableImport>();
        public List<ResolvedSourceItem> ResolvedSources { get; set; } = new List<ResolvedSourceItem>();
        public List<ResolvedTechnologyObjectSpec> ResolvedTechnologyObjects { get; set; } = new List<ResolvedTechnologyObjectSpec>();
    }
}
