using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class DeviceSpec
    {
        public string Name { get; set; }
        /// <summary>Optional slash-separated DeviceUserGroup folder path (e.g. "Line1/Cabinet_A").</summary>
        public string Group { get; set; }
        public string ItemName { get; set; }
        /// <summary>Catalog OrderNumber TypeIdentifier. Optional when FromMasterCopy is used.</summary>
        public string TypeIdentifier { get; set; }
        /// <summary>Optional: instantiate entire station from a GlobalLibrary/ProjectLibrary MasterCopy.</summary>
        public LibraryMasterCopyRef FromMasterCopy { get; set; }
        public IpConfigSpec Ip { get; set; }
        public DeviceSecuritySpec Security { get; set; }
        public List<ModuleSpec> Modules { get; set; } = new List<ModuleSpec>();
    }
}
