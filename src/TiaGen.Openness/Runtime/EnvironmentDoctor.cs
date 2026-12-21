using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Principal;

namespace TiaGen.Openness.Runtime
{
    public sealed class DoctorReport
    {
        public string ToolVersion { get; set; }
        public bool Ready { get; set; }
        public int TargetMajorVersion { get; set; }
        public bool Is64BitOs { get; set; }
        public string CurrentUser { get; set; }
        public bool IsInOpennessUserGroup { get; set; }
        public string ResolvedPublicApiDirectory { get; set; }
        public List<OpennessInstallationInfo> Installations { get; set; } = new List<OpennessInstallationInfo>();
        public WhitelistStatus Whitelist { get; set; }
        public List<string> Warnings { get; set; } = new List<string>();
    }

    public static class EnvironmentDoctor
    {
        public static DoctorReport Run(string exePath, int majorVersion = 17)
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
            string resolvedDir = OpennessRegistryLocator.ResolvePublicApiDirectory(majorVersion);
            var whitelist = WhitelistManager.CheckStatus(exePath, majorVersion);

            var warnings = new List<string>();
            if (!inGroup)
                warnings.Add("Current Windows user is NOT in local group 'Siemens TIA Openness'. Add user and re-logon.");
            if (string.IsNullOrWhiteSpace(resolvedDir))
                warnings.Add($"TIA Portal V{majorVersion} Openness PublicAPI not found in Registry or default directory.");
            if (!whitelist.IsValid)
                warnings.Add("Executable is not whitelisted (or hash changed after rebuild). Run 'tiagen setup whitelist' as Admin for headless mode.");

            var infoVer = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
                ?? "0.3.0";

            return new DoctorReport
            {
                ToolVersion = infoVer,
                Ready = Environment.Is64BitOperatingSystem && inGroup && !string.IsNullOrWhiteSpace(resolvedDir),
                TargetMajorVersion = majorVersion,
                Is64BitOs = Environment.Is64BitOperatingSystem,
                CurrentUser = identity?.Name,
                IsInOpennessUserGroup = inGroup,
                ResolvedPublicApiDirectory = resolvedDir,
                Installations = installs,
                Whitelist = whitelist,
                Warnings = warnings
            };
        }
    }
}
