using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiOptions
    {
        /// <summary>Target HMI device name declared in hardware.devices (or imported via CAx/AML).</summary>
        public string TargetDevice { get; set; }
        /// <summary>When true (default), compiles this HMI station after applying the manifest. Set false for skeleton HMIs without a start screen.</summary>
        public bool Compile { get; set; } = true;
        /// <summary>Library MasterCopies or Types to instantiate on the HMI (Screens, Templates, Popups, TagTables, Tags, Scripts).</summary>
        public List<HmiLibraryImportSpec> LibraryImports { get; set; } = new List<HmiLibraryImportSpec>();
        /// <summary>SimaticML XML files to import (Connection, TagTable, Tag, Screen, Template, Popup, Script, TextList, Cycle, Graphic).</summary>
        public List<HmiXmlImportSpec> XmlImports { get; set; } = new List<HmiXmlImportSpec>();
        /// <summary>Declarative HMI connections (created natively on WinCC Unified; use xmlImports for WinCC Comfort/Advanced).</summary>
        public List<HmiConnectionSpec> Connections { get; set; } = new List<HmiConnectionSpec>();
        /// <summary>Declarative HMI tag tables and tags (compiled to SimaticML XML on Comfort/Advanced or created natively on Unified).</summary>
        public List<HmiTagTableSpec> TagTables { get; set; } = new List<HmiTagTableSpec>();
        /// <summary>Declarative multilingual HMI text lists (compiled to SimaticML XML on Comfort/Advanced).</summary>
        public List<HmiTextListSpec> TextLists { get; set; } = new List<HmiTextListSpec>();
        /// <summary>Declarative HMI screen templates (compiled to SimaticML Hmi.Screen.ScreenTemplate XML on Comfort/Advanced).</summary>
        public List<HmiScreenSpec> Templates { get; set; } = new List<HmiScreenSpec>();
        /// <summary>Declarative HMI popup screens (compiled to SimaticML Hmi.Screen.ScreenPopup XML on Comfort/Advanced).</summary>
        public List<HmiScreenSpec> Popups { get; set; } = new List<HmiScreenSpec>();
        /// <summary>Declarative HMI screens (compiled to SimaticML Hmi.Screen.Screen XML on Comfort/Advanced).</summary>
        public List<HmiScreenSpec> Screens { get; set; } = new List<HmiScreenSpec>();
    }
}
