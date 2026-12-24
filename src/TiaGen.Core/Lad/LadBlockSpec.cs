using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    /// <summary>
    /// Declarative JSON model for a Siemens TIA Portal V17-V20 LAD block (OB, FC, FB)
    /// compiled deterministically into SimaticML XML (Interface/v5 + FlgNet/v4).
    /// </summary>
    public sealed class LadBlockSpec
    {
        /// <summary>OB | FC | FB</summary>
        public string BlockType { get; set; } = "FB";
        public string Name { get; set; }
        public bool AutoNumber { get; set; } = true;
        public int? Number { get; set; }
        /// <summary>For OB only: ProgramCycle (default), Startup, CyclicInterrupt, etc.</summary>
        public string SecondaryType { get; set; } = "ProgramCycle";
        /// <summary>Optional cycle time in microseconds for CyclicInterrupt OBs (e.g. 100000 = 100 ms). See <see cref="CyclicInterruptTiming"/>.</summary>
        public int? CyclicTimeUs { get; set; }
        /// <summary>Optional phase offset in microseconds for CyclicInterrupt OBs (default 0).</summary>
        public int? PhaseOffsetUs { get; set; }
        public bool OptimizedAccess { get; set; } = true;
        /// <summary>For FC only (default: Void).</summary>
        public string ReturnType { get; set; } = "Void";
        public Dictionary<string, string> Title { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
        public LadInterfaceSpec Interface { get; set; } = new LadInterfaceSpec();
        public List<LadNetworkSpec> Networks { get; set; } = new List<LadNetworkSpec>();
    }
}
