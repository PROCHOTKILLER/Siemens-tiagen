using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiScreenSpec
    {
        public string Name { get; set; }
        /// <summary>Optional screen number (applies to Screen; ignored for Template/Popup).</summary>
        public int? Number { get; set; }
        /// <summary>Optional subfolder path inside HMI Screens / Templates / Popups (e.g. "01_Main").</summary>
        public string TargetFolder { get; set; }
        /// <summary>Optional HMI template name linked to this screen (e.g. "Template_Main").</summary>
        public string Template { get; set; }
        public int Width { get; set; } = 800;
        public int Height { get; set; } = 480;
        public string BackColor { get; set; } = "182, 182, 182";
        public string GridColor { get; set; } = "0, 0, 0";
        public List<HmiScreenItemSpec> Items { get; set; } = new List<HmiScreenItemSpec>();
    }
}
