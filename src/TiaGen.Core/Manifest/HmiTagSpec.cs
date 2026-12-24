using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiTagSpec
    {
        public string Name { get; set; }
        /// <summary>HMI data type (Bool, Int, UInt, DInt, UDInt, Real, LReal, Byte, Word, DWord, String, WString).</summary>
        public string DataType { get; set; } = "Bool";
        /// <summary>Optional HMI connection name. Leave empty for an internal HMI tag.</summary>
        public string Connection { get; set; }
        /// <summary>Optional symbolic PLC tag path (e.g. "DB_Process.Run" or "Motor_Start").</summary>
        public string PlcTag { get; set; }
        /// <summary>Optional absolute PLC address when not using symbolic PlcTag.</summary>
        public string Address { get; set; }
        /// <summary>Acquisition cycle for external tags (e.g. "1 s", "500 ms", "100 ms").</summary>
        public string AcquisitionCycle { get; set; } = "1 s";
        /// <summary>CyclicOnUse | CyclicContinuous | OnDemand</summary>
        public string AcquisitionMode { get; set; } = "CyclicOnUse";
        /// <summary>Optional string length (for String / WString tags).</summary>
        public int? Length { get; set; }
        public string StartValue { get; set; }
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
    }
}
