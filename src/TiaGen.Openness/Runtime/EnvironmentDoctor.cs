using System;
using System.Collections.Generic;
using System.Security.Principal;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;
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
                    warnings.Add(TextFormat.Format(OpennessText.Doctor_DotNetTooOld, DotNetFrameworkRelease.Describe(dotNetRelease)));
                if (HostSystemInfo.IsWindows7OrOlder)
                    warnings.Add(OpennessText.Doctor_Windows7);
                if (!inGroup)
                    warnings.Add(OpennessText.Doctor_NotInUserGroup);
                if (string.IsNullOrWhiteSpace(resolvedDir))
                    warnings.Add(TextFormat.Format(OpennessText.Doctor_ApiNotFound, majorVersion));
                else if (!abiOk)
                    warnings.Add(TextFormat.Format(OpennessText.Doctor_AbiMismatch, compiledApi, resolvedDir, resolution?.ResolvedPublicApiVersion, majorVersion));
                if (!whitelist.IsValid)
                    warnings.Add(TextFormat.Format(OpennessText.Doctor_NotWhitelisted, majorVersion));
                if (OpennessRegistryLocator.HasTiaV21OrNewerInstalled())
                    warnings.Add(OpennessText.Doctor_V21Installed);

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
                // [ERROR HANDLING AND EDGE CASES] The group lookup fails when it does not exist or the domain is unreachable; both mean "not a member".
                return false;
            }
        }
    }
}
