namespace TiaGen.Core.Manifest
{
    public sealed class IoDeviceLinkSpec
    {
        /// <summary>Target IO-Device name (ET 200SP, SINAMICS, GSDML device, etc.).</summary>
        public string Device { get; set; }
        /// <summary>Optional PROFINET device name override.</summary>
        public string PnDeviceName { get; set; }
        /// <summary>Optional PROFINET device number (1..65535).</summary>
        public int? DeviceNumber { get; set; }
    }
}
