namespace TiaGen.Core.Manifest
{
    public sealed class IpConfigSpec
    {
        public string Subnet { get; set; }
        public string Address { get; set; }
        public string Mask { get; set; } = "255.255.255.0";
    }
}
