using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class HmiScreenItemSpec
    {
        /// <summary>TextField | Rectangle | Button | IOField | SymbolicIOField | Switch</summary>
        public string Kind { get; set; } = "TextField";
        public string Name { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Width { get; set; } = 200;
        public int Height { get; set; } = 32;
        public string BackColor { get; set; }
        public string ForeColor { get; set; }
        public string BorderColor { get; set; }
        public int? BorderWidth { get; set; }
        public int? CornerRadius { get; set; }
        public string FontFamily { get; set; } = "Tahoma";
        public int? FontSize { get; set; }
        /// <summary>Regular | Bold | Italic</summary>
        public string FontStyle { get; set; }
        /// <summary>Left | Center | Right</summary>
        public string HorizontalAlignment { get; set; }
        /// <summary>Top | Middle | Bottom</summary>
        public string VerticalAlignment { get; set; }
        /// <summary>Display text (TextField Text, or Button/Switch TextOff).</summary>
        public Dictionary<string, string> Text { get; set; } = new Dictionary<string, string>();
        /// <summary>Optional pressed/ON text for Button or Switch (TextOn).</summary>
        public Dictionary<string, string> TextOn { get; set; } = new Dictionary<string, string>();

        // Dynamic bindings (IOField, SymbolicIOField, Switch)
        /// <summary>HMI tag name bound to ProcessValue.</summary>
        public string Tag { get; set; }
        /// <summary>IOField/SymbolicIOField mode: Input | Output | InOutput (default InOutput for IOField/SymbolicIOField).</summary>
        public string Mode { get; set; }
        /// <summary>IOField format pattern (e.g. "999", "s999.9", "999.9", "99").</summary>
        public string FormatPattern { get; set; }
        /// <summary>IOField DataFormat: Decimal | String | Hexadecimal | Binary.</summary>
        public string DataFormat { get; set; }
        /// <summary>Optional IOField engineering unit suffix (e.g. "°C", "%", "bar", "Hz").</summary>
        public string Unit { get; set; }
        /// <summary>Optional decimal point shift for IOField.</summary>
        public int? ShiftDecimalPoint { get; set; }
        /// <summary>HMI TextList name bound to SymbolicIOField.</summary>
        public string TextList { get; set; }
        /// <summary>Number of visible dropdown items for SymbolicIOField (default 4).</summary>
        public int? CountVisibleItems { get; set; }
        /// <summary>Optional appearance animation (background/foreground color based on tag value range).</summary>
        public HmiAppearanceAnimationSpec Appearance { get; set; }
        /// <summary>Optional HMI events (Click, Press, Release, SwitchOn, SwitchOff, InputFinished).</summary>
        public List<HmiEventSpec> Events { get; set; } = new List<HmiEventSpec>();
    }
}
