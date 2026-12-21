using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    /// <summary>
    /// Declarative JSON model for a Siemens TIA Portal V17 LAD block (OB, FC, FB)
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
        public bool OptimizedAccess { get; set; } = true;
        /// <summary>For FC only (default: Void).</summary>
        public string ReturnType { get; set; } = "Void";
        public Dictionary<string, string> Title { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
        public LadInterfaceSpec Interface { get; set; } = new LadInterfaceSpec();
        public List<LadNetworkSpec> Networks { get; set; } = new List<LadNetworkSpec>();
    }

    public sealed class LadInterfaceSpec
    {
        public List<LadMemberSpec> Input { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Output { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> InOut { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Static { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Temp { get; set; } = new List<LadMemberSpec>();
        public List<LadMemberSpec> Constant { get; set; } = new List<LadMemberSpec>();
    }

    public sealed class LadMemberSpec
    {
        public string Name { get; set; }
        /// <summary>IEC type (Bool, Int, Real, Time, TON_TIME, TOF_TIME, TP_TIME) or PLC UDT ("UDT_MyType").</summary>
        public string DataType { get; set; }
        public string Version { get; set; }
        public string StartValue { get; set; }
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
    }

    public sealed class LadNetworkSpec
    {
        public Dictionary<string, string> Title { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
        /// <summary>Optional input logic tree (null = unconditional rung connected directly to Powerrail).</summary>
        public LadLogicNode Logic { get; set; }
        /// <summary>One or more parallel outputs/instructions executed when Logic is TRUE (or unconditionally).</summary>
        public List<LadOutputNode> Outputs { get; set; } = new List<LadOutputNode>();
    }

    public sealed class LadLogicNode
    {
        /// <summary>no | nc | and | or | p_trig | n_trig | cmp | ton | tof | tp</summary>
        public string Op { get; set; }
        /// <summary>For no, nc: global tag, DB path, or #local variable.</summary>
        public string Tag { get; set; }
        /// <summary>For p_trig, n_trig: edge memory bit (#sEdge or DB bit).</summary>
        public string Mem { get; set; }
        /// <summary>For and, or: child logic nodes.</summary>
        public List<LadLogicNode> Items { get; set; } = new List<LadLogicNode>();

        // For cmp: == | != | > | >= | < | <=
        public string Cmp { get; set; }
        public string DataType { get; set; }
        public string Left { get; set; }
        public string Right { get; set; }

        // For inline ton | tof | tp (IN from upstream rung, Q feeds downstream)
        public string Instance { get; set; }
        public string Pt { get; set; }
        public string Et { get; set; }
    }

    public sealed class LadOutputNode
    {
        /// <summary>coil | ncoil | set | reset | move | ton | tof | tp | call</summary>
        public string Op { get; set; }
        /// <summary>For coil, ncoil, set, reset.</summary>
        public string Tag { get; set; }

        // For move
        public string From { get; set; }
        public string To { get; set; }

        // For ton | tof | tp
        public string Instance { get; set; }
        public string Pt { get; set; }
        public string Et { get; set; }
        /// <summary>Optional coil tag wired directly to timer Q output.</summary>
        public string Q { get; set; }

        // For call (FB or FC)
        public string Block { get; set; }
        /// <summary>FB | FC</summary>
        public string BlockType { get; set; } = "FB";
        public List<LadCallParamSpec> Parameters { get; set; } = new List<LadCallParamSpec>();
    }

    public sealed class LadCallParamSpec
    {
        public string Name { get; set; }
        /// <summary>Input | Output | InOut | Return</summary>
        public string Section { get; set; } = "Input";
        public string DataType { get; set; } = "Bool";
        /// <summary>Bound tag/expression (null/empty = OpenCon for unconnected Output).</summary>
        public string Value { get; set; }
    }
}
