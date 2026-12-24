namespace TiaGen.Core.Lad
{
    /// <summary>Source of a power flow connection: the power rail or an output pin of a part.</summary>
    internal readonly struct PinRef
    {
        public readonly bool IsPowerrail;
        public readonly int UId;
        public readonly string PinName;

        private PinRef(bool isPowerrail, int uid, string pinName)
        {
            IsPowerrail = isPowerrail;
            UId = uid;
            PinName = pinName;
        }

        public static PinRef Powerrail => new PinRef(true, 0, null);
        public static PinRef Pin(int uid, string pinName) => new PinRef(false, uid, pinName);
        public string Key => IsPowerrail ? "POWERRAIL" : $"{UId}:{PinName}";
    }
}
