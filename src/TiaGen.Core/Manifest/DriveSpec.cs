using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    /// <summary>Settings of the Startdrive drive object of a device.</summary>
    public sealed class DriveSpec
    {
        public DriveTelegramSpec Telegram { get; set; }
        public List<DriveParameterSpec> Parameters { get; set; } = new List<DriveParameterSpec>();
    }
}
