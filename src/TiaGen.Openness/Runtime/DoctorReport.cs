using System.Collections.Generic;

namespace TiaGen.Openness.Runtime
{
    /// <summary>Result of the environment check done by <c>tiagen doctor</c>.</summary>
    public sealed class DoctorReport
    {
        public string ToolVersion { get; set; }
        public bool Ready { get; set; }
        public int TargetMajorVersion { get; set; }
        public int CompiledApiMajorVersion { get; set; }
        public bool Is64BitOs { get; set; }
        public string WindowsVersion { get; set; }
        public string DotNetFrameworkVersion { get; set; }
        public string CurrentUser { get; set; }
        public bool IsInOpennessUserGroup { get; set; }
        public string ResolvedPublicApiDirectory { get; set; }
        public string ResolvedPublicApiVersion { get; set; }
        public bool ApiAbiCompatible { get; set; }
        public bool UsingLtsCompatibilityBinding { get; set; }
        public List<int> InstalledSupportedVersions { get; set; } = new List<int>();
        public List<OpennessInstallationInfo> Installations { get; set; } = new List<OpennessInstallationInfo>();
        public WhitelistStatus Whitelist { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();
    }
}
