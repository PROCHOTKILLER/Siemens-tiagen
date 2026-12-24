using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class TechnologyObjectSpec
    {
        /// <summary>Name of the Technology Object DB (e.g. "PID_Zone1", "Axis_Conveyor").</summary>
        public string Name { get; set; }
        /// <summary>System library element name (e.g. "PID_Compact", "PID_Temp", "PID_3Step", "TO_SpeedAxis", "TO_PositioningAxis", "TO_SynchronousAxis", "TO_ExternalEncoder").</summary>
        public string Type { get; set; }
        /// <summary>System library element version (e.g. "2.4", "1.2", "6.0").</summary>
        public string Version { get; set; }
        /// <summary>Optional: path to a SimaticML Technology Object .xml file to import via TechnologicalObjects.Import().</summary>
        public string ImportXml { get; set; }
        /// <summary>Optional: instantiate TO from a GlobalLibrary or ProjectLibrary MasterCopy.</summary>
        public LibraryMasterCopyRef FromMasterCopy { get; set; }
        /// <summary>Replace | Skip | Fail (default: Replace)</summary>
        public string IfExists { get; set; } = "Replace";
        public bool? AutoNumber { get; set; }
        public int? Number { get; set; }
        /// <summary>Parameter overrides applied to TechnologicalInstanceDB.Parameters (with fallback to Interface.Members StartValue).</summary>
        public Dictionary<string, object> Parameters { get; set; } = new Dictionary<string, object>();
    }
}
