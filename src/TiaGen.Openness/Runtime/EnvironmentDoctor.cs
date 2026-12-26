using System;
using System.Collections.Generic;
using System.Security.Principal;
using TiaGen.Core.Runtime;

namespace TiaGen.Openness.Runtime
{
    /// <summary>Checks whether this machine and this user can run TIA Portal Openness.</summary>
    public static class EnvironmentDoctor
    {
        public static DoctorReport Run(string exePath, int majorVersion = 17, string explicitApiDir = null)
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                bool inGroup = IsInOpennessGroup(identity);
                int compiledApi = OpennessRegistryLocator.GetCompiledApiMajorVersion();
                OpennessResolutionResult resolution = OpennessRegistryLocator.ResolvePublicApi(majorVersion, explicitApiDir);
                string resolvedDir = resolution?.PublicApiDirectory;
                bool abiOk = resolution != null && resolution.IsExactAbiMatch;
                WhitelistStatus whitelist = WhitelistManager.CheckStatus(exePath, majorVersion);
                int? dotNetRelease = HostSystemInfo.GetDotNetFrameworkRelease();
                bool dotNetOk = DotNetFrameworkRelease.IsSupported(dotNetRelease);

                var warnings = new List<string>();
                if (!dotNetOk)
                    warnings.Add($".NET Framework 4.8 or newer is required, but version {DotNetFrameworkRelease.Describe(dotNetRelease)} is installed. Install the .NET Framework 4.8 Runtime and restart Windows.");
                if (HostSystemInfo.IsWindows7OrOlder)
                    warnings.Add("Windows 7 / Server 2008 R2: tiagen has not been tested with TIA Portal on this Windows version. Run 'scripts/e2e-smoke.ps1' before working on real projects.");
                if (!inGroup)
                    warnings.Add("Current Windows user is NOT in local group 'Siemens TIA Openness'. Add user and re-logon.");
                if (string.IsNullOrWhiteSpace(resolvedDir))
                    warnings.Add($"TIA Portal V{majorVersion} Openness PublicAPI not found in Registry or install directory.");
                else if (!abiOk)
                    warnings.Add($"ABI version mismatch: tiagen is compiled against Openness V{compiledApi}, but resolved '{resolvedDir}' ({resolution?.ResolvedPublicApiVersion}). Install TIA Portal V{majorVersion} Openness LTS V{compiledApi} API or rebuild tiagen with '-p:TiaPortalMajorVersion={majorVersion}'.");
                if (!whitelist.IsValid)
                    warnings.Add($"Executable is not whitelisted for V{majorVersion} (or hash changed after rebuild). Run 'tiagen setup whitelist --tia {majorVersion}' (or '--tia all') as Admin for headless mode.");
                if (OpennessRegistryLocator.HasTiaV21OrNewerInstalled())
                    warnings.Add("TIA Portal V21 detected: V21 uses modular PublicAPI\\V21\\net48 assemblies without V17-V20 LTS APIs. TiaGen targets TIA Portal V17-V20.");

                return new DoctorReport
                {
                    ToolVersion = ToolVersion.Current,
                    Ready = Environment.Is64BitOperatingSystem && dotNetOk && inGroup && !string.IsNullOrWhiteSpace(resolvedDir) && abiOk,
                    TargetMajorVersion = majorVersion,
                    CompiledApiMajorVersion = compiledApi,
                    Is64BitOs = Environment.Is64BitOperatingSystem,
                    WindowsVersion = HostSystemInfo.GetWindowsVersion(),
                    DotNetFrameworkVersion = DotNetFrameworkRelease.Describe(dotNetRelease),
                    CurrentUser = identity.Name,
                    IsInOpennessUserGroup = inGroup,
                    ResolvedPublicApiDirectory = resolvedDir,
                    ResolvedPublicApiVersion = resolution?.ResolvedPublicApiVersion,
                    ApiAbiCompatible = abiOk,
                    UsingLtsCompatibilityBinding = resolution != null && resolution.IsLtsCompatibilityBinding,
                    InstalledSupportedVersions = OpennessRegistryLocator.DetectInstalledSupportedMajorVersions(),
                    Installations = OpennessRegistryLocator.DiscoverInstallations(),
                    Whitelist = whitelist,
                    Warnings = warnings
                };
            }
        }

        private static bool IsInOpennessGroup(WindowsIdentity identity)
        {
            try
            {
                return new WindowsPrincipal(identity).IsInRole("Siemens TIA Openness");
            }
            catch (SystemException)
            {
                // The group lookup fails when it does not exist or the domain is unreachable; both mean "not a member".
                return false;
            }
        }
    }
}
