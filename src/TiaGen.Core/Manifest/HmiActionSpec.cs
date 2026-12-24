namespace TiaGen.Core.Manifest
{
    public sealed class HmiActionSpec
    {
        /// <summary>ActivateScreen | ShowPopupScreen | ClosePopup | SetBit | ResetBit | InvertBit | SetTag | IncreaseTag | DecreaseTag</summary>
        public string Function { get; set; }
        /// <summary>Target screen name, popup name (or "self" for ClosePopup), or HMI tag name.</summary>
        public string Target { get; set; }
        /// <summary>Popup X coordinate (for ShowPopupScreen).</summary>
        public int X { get; set; }
        /// <summary>Popup Y coordinate (for ShowPopupScreen).</summary>
        public int Y { get; set; }
        /// <summary>Popup display mode: -1 (Toggle), 0 (Off/Close), 1 (On/Open). Default -1 for ShowPopupScreen, 0 for ClosePopup.</summary>
        public int? DisplayMode { get; set; }
        /// <summary>Numeric or string value for SetTag / IncreaseTag / DecreaseTag.</summary>
        public string Value { get; set; }
        /// <summary>Optional focus object number for ActivateScreen (default 0).</summary>
        public int ObjectNumber { get; set; }
    }
}
