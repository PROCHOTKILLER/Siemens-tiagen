using System.Collections.Generic;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Planning
{
    public sealed class ResolvedLibraryReference
    {
        public string Alias { get; set; }
        public string AbsolutePath { get; set; }
        public string OpenMode { get; set; }
    }

    public sealed class ResolvedSourceItem
    {
        public string Kind { get; set; }
        public string SourceName { get; set; }
        public string AbsolutePath { get; set; }
        public string TargetGroup { get; set; }
        public bool KeepOnError { get; set; }
    }

    public sealed class ResolvedTechnologyObjectSpec
    {
        public TechnologyObjectSpec Spec { get; set; }
        public string ImportXmlAbsolute { get; set; }
    }

    public sealed class ResolvedPlcPlan
    {
        public string TargetDevice { get; set; }
        public PlcOptions Options { get; set; }
        public List<LibraryImportSpec> ResolvedLibraryImports { get; set; } = new List<LibraryImportSpec>();
        public List<ResolvedSourceItem> ResolvedSources { get; set; } = new List<ResolvedSourceItem>();
        public List<ResolvedTechnologyObjectSpec> ResolvedTechnologyObjects { get; set; } = new List<ResolvedTechnologyObjectSpec>();
    }

    public sealed class ResolvedHmiXmlImport
    {
        public string Kind { get; set; }
        public string SourceName { get; set; }
        public string AbsolutePath { get; set; }
        public string TargetFolder { get; set; }
    }

    public sealed class ResolvedHmiPlan
    {
        public string TargetDevice { get; set; }
        public HmiOptions Options { get; set; }
        public List<HmiLibraryImportSpec> ResolvedLibraryImports { get; set; } = new List<HmiLibraryImportSpec>();
        public List<ResolvedHmiXmlImport> ResolvedXmlImports { get; set; } = new List<ResolvedHmiXmlImport>();
    }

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
