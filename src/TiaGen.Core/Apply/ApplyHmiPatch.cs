using System.Collections.Generic;
using TiaGen.Core.Manifest;

namespace TiaGen.Core.Apply
{
    /// <summary>The 'hmi' section of a patch: everything a manifest can declare, and deletions, which only make sense in an existing project.</summary>
    public sealed class ApplyHmiPatch : HmiOptions
    {
        /// <summary>Names of screens to delete, in any screen folder.</summary>
        public List<string> DeleteScreens { get; set; } = new List<string>();
        /// <summary>Names of popup screens to delete, in any popup folder (WinCC Comfort/Advanced).</summary>
        public List<string> DeletePopups { get; set; } = new List<string>();
    }
}
