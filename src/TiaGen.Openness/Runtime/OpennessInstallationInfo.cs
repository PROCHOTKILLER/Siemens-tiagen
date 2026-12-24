namespace TiaGen.Openness.Runtime
{
    /// <summary>One Openness PublicAPI registered on this machine.</summary>
    public sealed class OpennessInstallationInfo
    {
        public string PortalVersionKey { get; set; }
        public string PublicApiVersion { get; set; }
        public string EngineeringDllPath { get; set; }
        public string PublicApiDirectory { get; set; }
    }
}
