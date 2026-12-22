using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Principal;
using TiaGen.Core.Runtime;

namespace TiaGen.Openness.Runtime
{
    public sealed class DoctorReport
    {
        public string ToolVersion { get; set; }
        public bool Ready { get; set; }
        public int TargetMajorVersion { get; set; }
        public int CompiledApiMajorVersion { get; set; }
        public bool Is64BitOs { get; set; }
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

    public static class EnvironmentDoctor
    {
        public static DoctorReport Run(string exePath, int majorVersion = 17, string explicitApiDir = null)
        {
            var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            bool inGroup = false;
            try
            {
                inGroup = principal.IsInRole("Siemens TIA Openness");
            }
            catch
            {
                inGroup = false;
            }

            var installs = OpennessRegistryLocator.DiscoverInstallations();
            var supportedVersions = OpennessRegistryLocator.DetectInstalledSupportedMajorVersions();
            int compiledApi = OpennessRegistryLocator.GetCompiledApiMajorVersion();
            OpennessResolutionResult resolution = OpennessRegistryLocator.ResolvePublicApi(majorVersion, explicitApiDir);
            string resolvedDir = resolution?.PublicApiDirectory;
            bool abiOk = resolution != null && resolution.IsExactAbiMatch;
            var whitelist = WhitelistManager.CheckStatus(exePath, majorVersion);

            var warnings = new List<string>();
            if (!inGroup)
                warnings.Add("Current Windows user is NOT in local group 'Siemens TIA Openness'. Add user and re-logon.");
            if (string.IsNullOrWhiteSpace(resolvedDir))
                warnings.Add($"TIA Portal V{majorVersion} Openness PublicAPI not found in Registry or install directory.");
            else if (!abiOk)
                warnings.Add($"ABI version mismatch: tiagen is compiled against Openness V{compiledApi}, but resolved '{resolvedDir}' ({resolution?.ResolvedPublicApiVersion}). Install TIA Portal V{majorVersion} Openness LTS V{compiledApi} API or rebuild tiagen with '-p:TiaPortalMajorVersion={majorVersion}'.");
            if (!whitelist.IsValid)
                warnings.Add($"Executable is not whitelisted for V{majorVersion} (or hash changed after rebuild). Run 'tiagen setup whitelist --tia {majorVersion}' (or '--tia all') as Admin for headless mode.");
            if (OpennessRegistryLocator.HasTiaV21OrNewerInstalled())
                warnings.Add("TIA Portal V21 detected: V21 uses modular PublicAPI\\V21\\net48 assemblies without V17-V20 LTS APIs. TiaGen v1.0.0 targets TIA Portal V17-V20.");

            var infoVer = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
                ?? "1.0.0";

            return new DoctorReport
            {
                ToolVersion = infoVer,
                Ready = Environment.Is64BitOperatingSystem && inGroup && !string.IsNullOrWhiteSpace(resolvedDir) && abiOk,
                TargetMajorVersion = majorVersion,
                CompiledApiMajorVersion = compiledApi,
                Is64BitOs = Environment.Is64BitOperatingSystem,
                CurrentUser = identity?.Name,
                IsInOpennessUserGroup = inGroup,
                ResolvedPublicApiDirectory = resolvedDir,
                ResolvedPublicApiVersion = resolution?.ResolvedPublicApiVersion,
                ApiAbiCompatible = abiOk,
                UsingLtsCompatibilityBinding = resolution != null && resolution.IsLtsCompatibilityBinding,
                InstalledSupportedVersions = supportedVersions,
                Installations = installs,
                Whitelist = whitelist,
                Warnings = warnings
            };
        }
    }
}
