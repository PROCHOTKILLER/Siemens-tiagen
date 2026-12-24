using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    public sealed class LadMemberSpec
    {
        public string Name { get; set; }
        /// <summary>IEC type (Bool, Int, Real, Time, TON_TIME, TOF_TIME, TP_TIME, TONR_TIME, CTU_INT, CTD_INT, CTUD_INT, CTU_DINT, etc.) or PLC UDT ("UDT_MyType").</summary>
        public string DataType { get; set; }
        public string Version { get; set; }
        public string StartValue { get; set; }
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
    }
}
