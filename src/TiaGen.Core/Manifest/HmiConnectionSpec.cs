namespace TiaGen.Core.Manifest
{
    public sealed class HmiConnectionSpec
    {
        public string Name { get; set; }
        /// <summary>e.g. "SIMATIC S7 1500" / "SIMATIC S7 1200"</summary>
        public string CommunicationDriver { get; set; } = "SIMATIC S7 1500";
        /// <summary>Partner PLC device or station name.</summary>
        public string Partner { get; set; }
        public string Station { get; set; }
        public string Node { get; set; }
        public bool Disabled { get; set; } = false;
        public string Comment { get; set; }
    }
}
