using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace TiaGen.Openness.Runtime
{
    public sealed class OpennessInstallationInfo
    {
        public string PortalVersionKey { get; set; }
        public string PublicApiVersion { get; set; }
        public string EngineeringDllPath { get; set; }
        public string PublicApiDirectory { get; set; }
    }

    public static class OpennessRegistryLocator
    {
        private const string BaseRegistryPath = @"SOFTWARE\Siemens\Automation\Openness";

        public static List<OpennessInstallationInfo> DiscoverInstallations()
        {
            var results = new List<OpennessInstallationInfo>();
            using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                                            .OpenSubKey(BaseRegistryPath))
            {
                if (baseKey == null) return results;

                foreach (string verKeyName in baseKey.GetSubKeyNames())
                {
                    using (var pubKey = baseKey.OpenSubKey(verKeyName + @"\PublicAPI"))
                    {
                        if (pubKey == null) continue;
                        foreach (string apiVer in pubKey.GetSubKeyNames())
                        {
                            using (var leaf = pubKey.OpenSubKey(apiVer))
                            {
                                string dllPath = leaf?.GetValue("Siemens.Engineering") as string;
                                if (!string.IsNullOrWhiteSpace(dllPath) && File.Exists(dllPath))
                                {
                                    results.Add(new OpennessInstallationInfo
                                    {
                                        PortalVersionKey = verKeyName,
                                        PublicApiVersion = apiVer,
                                        EngineeringDllPath = dllPath,
                                        PublicApiDirectory = Path.GetDirectoryName(dllPath)
                                    });
                                }
                            }
                        }
                    }
                }
            }
            return results;
        }

        public static string ResolvePublicApiDirectory(int majorVersion = 17)
        {
            string prefix = majorVersion + ".";
            var installs = DiscoverInstallations();

            var match = installs
                .Where(i => i.PortalVersionKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(i => i.PublicApiVersion, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (match != null) return match.PublicApiDirectory;

            // Fallback to default Siemens V17 install location
            string fallback = $@"C:\Program Files\Siemens\Automation\Portal V{majorVersion}\PublicAPI\V{majorVersion}";
            if (File.Exists(Path.Combine(fallback, "Siemens.Engineering.dll")))
                return fallback;

            return null;
        }
    }
}
