namespace TiaGen.Core.Manifest
{
    public sealed class HmiAppearanceRangeSpec
    {
        public int From { get; set; }
        public int To { get; set; }
        public string BackColor { get; set; } = "0, 255, 0";
        public string ForeColor { get; set; } = "0, 0, 0";
        /// <summary>No | Standard</summary>
        public string Flashing { get; set; } = "No";
    }
}
