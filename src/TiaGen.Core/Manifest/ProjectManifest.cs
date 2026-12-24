using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class ProjectManifest
    {
        public string SchemaVersion { get; set; } = "1.0";
        public TiaOptions Tia { get; set; } = new TiaOptions();
        public ProjectOptions Project { get; set; } = new ProjectOptions();
        public List<LibraryReference> Libraries { get; set; } = new List<LibraryReference>();
        public HardwareOptions Hardware { get; set; } = new HardwareOptions();
        /// <summary>Single-PLC shorthand (fully compatible with v0.1–v0.7 manifests).</summary>
        public PlcOptions Plc { get; set; }
        /// <summary>Multi-PLC configurations (v0.8.0+). May be used instead of or alongside 'plc'.</summary>
        public List<PlcOptions> Plcs { get; set; } = new List<PlcOptions>();
        /// <summary>HMI target configurations (WinCC Comfort/Advanced HmiTarget & WinCC Unified HmiSoftware, v0.8.0+).</summary>
        public List<HmiOptions> Hmis { get; set; } = new List<HmiOptions>();
    }
}
