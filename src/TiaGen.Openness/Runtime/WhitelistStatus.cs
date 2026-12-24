using System;

namespace TiaGen.Openness.Runtime
{
    /// <summary>Compares the fingerprint of an executable with its Openness whitelist entry in the registry.</summary>
    public sealed class WhitelistStatus
    {
        public int TiaMajorVersion { get; set; }
        public string ExecutablePath { get; set; }
        public string ExpectedHash { get; set; }
        public string ExpectedDateModifiedUtc { get; set; }
        public string RegisteredHash { get; set; }
        public string RegisteredDateModifiedUtc { get; set; }
        public bool IsValid =>
            string.Equals(ExpectedHash, RegisteredHash, StringComparison.Ordinal) &&
            string.Equals(ExpectedDateModifiedUtc, RegisteredDateModifiedUtc, StringComparison.Ordinal);
    }
}
