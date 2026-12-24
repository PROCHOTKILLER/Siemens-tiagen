namespace TiaGen.Core.Export
{
    public sealed class IoAddressInfo
    {
        public string ModuleName { get; set; }
        public int Slot { get; set; }
        public string IoType { get; set; }
        public int StartAddress { get; set; }
        public int LengthBits { get; set; }
    }
}
