namespace TiaGen.Core.Export
{
    /// <summary>
    /// Identifies one endpoint of a FlgNet wire.
    /// </summary>
    internal readonly struct WireEnd
    {
        public readonly string Kind; // POWERRAIL | IDENT | PIN | OPEN
        public readonly string UId;
        public readonly string Pin;

        public WireEnd(string kind, string uid = null, string pin = null)
        {
            Kind = kind;
            UId = uid;
            Pin = pin;
        }
    }
}
