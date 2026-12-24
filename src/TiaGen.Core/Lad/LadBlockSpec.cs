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
        /// <summary>IEC type (Bool, Int, Real, Time, TON_TIME, TOF_TIME, TP_TIME, TONR_TIME, CTU_INT, CTD_INT, CTUD_INT, CTU_DINT, etc.) or PLC UDT ("UDT_MyType").</summary>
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
        /// <summary>
        /// no | nc | not | and | or | p_trig | n_trig | cmp | in_range | out_range |
        /// ton | tof | tp | tonr | ctu | ctd | ctud | sr | rs
        /// </summary>
        public string Op { get; set; }
        /// <summary>For no, nc, sr, rs: global tag, DB path (including array[idx] and .%X0 bit slice), or #local variable.</summary>
        public string Tag { get; set; }
        /// <summary>For p_trig, n_trig: edge memory bit (#sEdge or DB bit).</summary>
        public string Mem { get; set; }
        /// <summary>For and, or: child logic nodes.</summary>
        public List<LadLogicNode> Items { get; set; } = new List<LadLogicNode>();

        // For cmp: == | != | > | >= | < | <=
        public string Cmp { get; set; }
        /// <summary>Data type for cmp / in_range / out_range / counters (e.g. Int, DInt, Real).</summary>
        public string DataType { get; set; }
        public string Left { get; set; }
        public string Right { get; set; }

        // For in_range / out_range
        public string Min { get; set; }
        public string Value { get; set; }
        public string Max { get; set; }

        // For inline ton | tof | tp | tonr
        public string Instance { get; set; }
        public string Pt { get; set; }
        public string Et { get; set; }

        // For inline ctu | ctd | ctud | tonr | sr | rs
        public string Pv { get; set; }
        public string Cv { get; set; }
        public string Reset { get; set; }
        public string Load { get; set; }
        public string Cd { get; set; }
        public string Set { get; set; }
        public LadLogicNode ResetLogic { get; set; }
        public LadLogicNode SetLogic { get; set; }
    }

    public sealed class LadOutputNode
    {
        /// <summary>
        /// coil | ncoil | set | reset | sr | rs | move |
        /// ton | tof | tp | tonr | ctu | ctd | ctud |
        /// add | sub | mul | div | mod | max | min | limit |
        /// convert | norm_x | scale_x | call
        /// </summary>
        public string Op { get; set; }
        /// <summary>For coil, ncoil, set, reset, sr, rs.</summary>
        public string Tag { get; set; }

        // For move / convert
        public string From { get; set; }
        public string To { get; set; }

        // For ton | tof | tp | tonr
        public string Instance { get; set; }
        public string Pt { get; set; }
        public string Et { get; set; }
        /// <summary>Optional coil tag wired directly to timer/counter/flip-flop Q (or QU for CTUD) output.</summary>
        public string Q { get; set; }

        // For ctu | ctd | ctud
        public string Pv { get; set; }
        public string Cv { get; set; }
        /// <summary>Optional coil tag wired to CTUD.QD output.</summary>
        public string Qd { get; set; }
        public string Reset { get; set; }
        public string Load { get; set; }
        public string Cd { get; set; }

        // For sr | rs
        public string Set { get; set; }
        public LadLogicNode ResetLogic { get; set; }
        public LadLogicNode SetLogic { get; set; }

        // For math (add, sub, mul, div, mod, max, min, limit), convert, norm_x, scale_x
        public string DataType { get; set; }
        public string SrcType { get; set; }
        public string DestType { get; set; }
        public string In1 { get; set; }
        public string In2 { get; set; }
        /// <summary>Optional list of 2+ inputs for multi-input Add / Mul / Max / Min instructions.</summary>
        public List<string> Inputs { get; set; } = new List<string>();
        public string Min { get; set; }
        public string Value { get; set; }
        public string Max { get; set; }
        public string Out { get; set; }

        // For call (FB, FC, or SystemFB such as PID_Temp / PID_Compact)
        public string Block { get; set; }
        /// <summary>FB | FC | SystemFB</summary>
        public string BlockType { get; set; } = "FB";
        /// <summary>Optional instruction version for SystemFB calls (e.g. "1.1" for PID_Temp, "2.3" for PID_Compact).</summary>
        public string Version { get; set; }
        public List<LadCallParamSpec> Parameters { get; set; } = new List<LadCallParamSpec>();

        /// <summary>
        /// Optional series-chained outputs wired from this instruction's ENO (or Q/QU/q for timers/counters/SR/RS).
        /// </summary>
        public List<LadOutputNode> Then { get; set; } = new List<LadOutputNode>();
    }

    public sealed class LadCallParamSpec
    {
        public string Name { get; set; }
        /// <summary>Input | Output | InOut | Return</summary>
        public string Section { get; set; } = "Input";
        public string DataType { get; set; } = "Bool";
        /// <summary>Bound tag/expression (null/empty = OpenCon for unconnected Output/Input).</summary>
        public string Value { get; set; }
    }
}
