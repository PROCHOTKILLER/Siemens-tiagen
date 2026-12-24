using System.Collections.Generic;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Planning
{
    public sealed class ResolvedHmiPlan
    {
        public string TargetDevice { get; set; }
        public HmiOptions Options { get; set; }
        public List<HmiLibraryImportSpec> ResolvedLibraryImports { get; set; } = new List<HmiLibraryImportSpec>();
        public List<ResolvedHmiXmlImport> ResolvedXmlImports { get; set; } = new List<ResolvedHmiXmlImport>();
    }
}
