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
        public List<LibraryImportSpec> ResolvedLibraryImports { get; set; } = new List<LibraryImportSpec>();
        public List<ResolvedSourceItem> ResolvedSources { get; set; } = new List<ResolvedSourceItem>();
        public List<ResolvedTechnologyObjectSpec> ResolvedTechnologyObjects { get; set; } = new List<ResolvedTechnologyObjectSpec>();
    }
}
