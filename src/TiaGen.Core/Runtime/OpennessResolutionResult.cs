namespace TiaGen.Core.Runtime
{
    public sealed class OpennessResolutionResult
    {
        public int TargetPortalMajor { get; set; }
        public int CompiledApiMajor { get; set; }
        public string ResolvedPortalVersionKey { get; set; }
        public string ResolvedPublicApiVersion { get; set; }
        public string PublicApiDirectory { get; set; }
        public bool IsExactAbiMatch { get; set; }
        public bool IsLtsCompatibilityBinding =>
            IsExactAbiMatch && TargetPortalMajor > CompiledApiMajor;
        public string ResolutionSource { get; set; }
    }
}
