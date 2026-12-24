using TiaGen.Core.Manifest;

namespace TiaGen.Core.Apply
{
    /// <summary>
    /// Declarative incremental patch file schema for 'tiagen apply &lt;project.ap17&gt; --patch &lt;patch.json&gt;'.
    /// </summary>
    public sealed class ApplyPatchDocument
    {
        public string SchemaVersion { get; set; } = "1.0";
        /// <summary>Target PLC or HMI device name (optional if project contains a single PLC).</summary>
        public string TargetDevice { get; set; }
        public ApplyPlcPatch Plc { get; set; }
        public HmiOptions Hmi { get; set; }
    }
}
