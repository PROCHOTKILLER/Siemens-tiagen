namespace TiaGen.Core.Manifest
{
    public sealed class DriveParameterSpec
    {
        /// <summary>Writable parameter, e.g. p1082 or p640[0].</summary>
        public string Name { get; set; }
        public object Value { get; set; }
    }
}
