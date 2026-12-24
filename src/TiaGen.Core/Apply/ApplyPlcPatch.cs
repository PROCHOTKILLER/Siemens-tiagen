using System.Collections.Generic;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Apply
{
    public sealed class ApplyPlcPatch
    {
        public bool CleanupExternalSources { get; set; } = true;
        public List<TagTableSpec> TagTables { get; set; } = new List<TagTableSpec>();
        public List<ExternalSourceSpec> Sources { get; set; } = new List<ExternalSourceSpec>();
        public List<InstanceDbSpec> InstanceDbs { get; set; } = new List<InstanceDbSpec>();
        public List<TechnologyObjectSpec> TechnologyObjects { get; set; } = new List<TechnologyObjectSpec>();
        public List<StartValueOverrideSpec> StartValueOverrides { get; set; } = new List<StartValueOverrideSpec>();
        /// <summary>Block names to remove from the target PLC (subject to Safety and Know-How protection guards).</summary>
        public List<string> DeleteBlocks { get; set; } = new List<string>();
    }
}
