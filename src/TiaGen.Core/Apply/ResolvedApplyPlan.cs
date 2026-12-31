using System.Collections.Generic;
using TiaGen.Core.Planning;

namespace TiaGen.Core.Apply
{
    public sealed class ResolvedApplyPlan
    {
        public string ProjectPathAbsolute { get; set; }
        public string TargetDevice { get; set; }
        public bool HasPlcChanges { get; set; }
        public bool HasHmiChanges { get; set; }
        public ResolvedPlcPlan PlcPlan { get; set; }
        public ResolvedHmiPlan HmiPlan { get; set; }
        public List<string> DeleteBlocks { get; set; } = new List<string>();
        /// <summary>HMI screens to delete before the HMI changes are applied.</summary>
        public List<string> DeleteScreens { get; set; } = new List<string>();
        /// <summary>HMI popup screens to delete before the HMI changes are applied.</summary>
        public List<string> DeletePopups { get; set; } = new List<string>();
        /// <summary>
        /// All PLC blocks and Technology Objects that will be created, overwritten, modified or deleted
        /// (checked against Safety and Know-How guards). Absolute names have the form "FC10".
        /// </summary>
        public List<string> AffectedBlockNames { get; set; } = new List<string>();
        /// <summary>All PLC UDT/Type names extracted from source files (checked against Know-How protection guards).</summary>
        public List<string> AffectedTypeNames { get; set; } = new List<string>();
    }
}
