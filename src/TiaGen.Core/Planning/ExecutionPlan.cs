using System.Collections.Generic;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Planning
{
    public sealed class ExecutionPlan
    {
        public int TiaMajorVersion { get; set; }
        public string ProjectName { get; set; }
        public string TargetDirectoryAbsolute { get; set; }
        public string ExpectedProjectFileAbsolute { get; set; }
        public string TemplateArchiveAbsolute { get; set; }
        public string AmlImportFileAbsolute { get; set; }
        public ProjectManifest Manifest { get; set; }
        public List<ResolvedLibraryReference> ResolvedLibraries { get; set; } = new List<ResolvedLibraryReference>();

        /// <summary>Primary (first) PLC resolved items — preserved for backward compatibility.</summary>
        public List<LibraryImportSpec> ResolvedLibraryImports { get; set; } = new List<LibraryImportSpec>();
        public List<ResolvedSourceItem> ResolvedSources { get; set; } = new List<ResolvedSourceItem>();
        public List<ResolvedTechnologyObjectSpec> ResolvedTechnologyObjects { get; set; } = new List<ResolvedTechnologyObjectSpec>();

        /// <summary>All resolved PLC plans (supports both legacy $.plc and multi-PLC $.plcs).</summary>
        public List<ResolvedPlcPlan> ResolvedPlcs { get; set; } = new List<ResolvedPlcPlan>();

        /// <summary>All resolved HMI plans ($.hmis).</summary>
        public List<ResolvedHmiPlan> ResolvedHmis { get; set; } = new List<ResolvedHmiPlan>();
    }
}
