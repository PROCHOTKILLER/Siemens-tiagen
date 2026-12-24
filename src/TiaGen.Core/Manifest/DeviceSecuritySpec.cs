using TiaGen.Core.Json;

namespace TiaGen.Core.Manifest
{
    public sealed class DeviceSecuritySpec
    {
        /// <summary>Optional toggle for TIA Portal V19+ CPUs (FW V3.1+/V4.7+) to enable legacy access-level protection instead of UMAC.</summary>
        public bool? EnableLegacyAccessControl { get; set; }
        /// <summary>FullAccess | ReadAccess | HMIAccess | NoAccess | FullAccessIncludingFailsafe</summary>
        public string AccessLevel { get; set; } = "FullAccess";
        [Secret]
        public string FullAccessPassword { get; set; }
        [Secret]
        public string ReadAccessPassword { get; set; }
        [Secret]
        public string HmiAccessPassword { get; set; }

        /// <summary>Protect | Unprotect | Skip (for S7-1500 FW >= V2.9 / S7-1200 FW >= V4.5)</summary>
        public string MasterSecretMode { get; set; } = "Protect";
        [Secret]
        public string MasterSecretPassword { get; set; }

        /// <summary>Optional CPU Display password (removes S7-1500 display warning if set)</summary>
        [Secret]
        public string DisplayPassword { get; set; }
    }
}
