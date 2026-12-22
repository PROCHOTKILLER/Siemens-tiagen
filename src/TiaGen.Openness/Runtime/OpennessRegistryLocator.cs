using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;
using TiaGen.Core.Runtime;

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
        private const string InstalledSwBasePath = @"SOFTWARE\Siemens\Automation\_InstalledSW";

        public static int GetCompiledApiMajorVersion()
        {
            try
            {
                AssemblyName engRef = typeof(OpennessRegistryLocator).Assembly
                    .GetReferencedAssemblies()
                    .FirstOrDefault(a => string.Equals(a.Name, "Siemens.Engineering", StringComparison.OrdinalIgnoreCase));

                if (engRef?.Version != null && engRef.Version.Major >= 17)
                    return engRef.Version.Major;
            }
            catch { }

            return 17;
        }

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

        public static List<int> DetectInstalledSupportedMajorVersions()
        {
            var set = new SortedSet<int>();
            foreach (int v in OpennessVersionSelector.GetInstalledSupportedMajors(ToCandidates(DiscoverInstallations())))
                set.Add(v);

            for (int v = OpennessVersionSelector.MinSupportedMajor; v <= OpennessVersionSelector.MaxSupportedMajor; v++)
            {
                if (set.Contains(v)) continue;
                string portalRoot = FindPortalInstallRoot(v);
                if (!string.IsNullOrWhiteSpace(portalRoot) &&
                    (File.Exists(Path.Combine(portalRoot, "PublicAPI", "V17", "Siemens.Engineering.dll")) ||
                     File.Exists(Path.Combine(portalRoot, "PublicAPI", $"V{v}", "Siemens.Engineering.dll"))))
                {
                    set.Add(v);
                }
            }

            return set.ToList();
        }

        public static bool HasTiaV21OrNewerInstalled()
        {
            if (OpennessVersionSelector.HasVersionOrHigher(ToCandidates(DiscoverInstallations()), 21))
                return true;

            return Directory.Exists(@"C:\Program Files\Siemens\Automation\Portal V21\PublicAPI\V21");
        }

        /// <summary>
        /// Auto-detects the preferred TIA Portal major version installed on this machine
        /// (defaults to preferredFallback if installed, otherwise highest installed V17-V20).
        /// </summary>
        public static int DetectDefaultMajorVersion(int preferredFallback = 17)
        {
            var versions = DetectInstalledSupportedMajorVersions();
            if (versions.Contains(preferredFallback))
                return preferredFallback;
            if (versions.Count > 0)
                return versions.Max();
            return preferredFallback;
        }

        public static OpennessResolutionResult ResolvePublicApi(
            int targetPortalMajor = 17,
            string explicitApiDir = null)
        {
            int compiledApiMajor = GetCompiledApiMajorVersion();

            // 1. Explicit --tia-api-dir or TIAGEN_TIA_API_DIR environment variable
            string overrideDir = !string.IsNullOrWhiteSpace(explicitApiDir)
                ? explicitApiDir
                : Environment.GetEnvironmentVariable("TIAGEN_TIA_API_DIR");

            if (!string.IsNullOrWhiteSpace(overrideDir))
            {
                string full = Path.GetFullPath(overrideDir);
                string dll = Path.Combine(full, "Siemens.Engineering.dll");
                if (File.Exists(dll))
                {
                    int? dllMajor = TryReadAssemblyMajor(dll);
                    return new OpennessResolutionResult
                    {
                        TargetPortalMajor = targetPortalMajor,
                        CompiledApiMajor = compiledApiMajor,
                        ResolvedPortalVersionKey = $"{targetPortalMajor}.0",
                        ResolvedPublicApiVersion = dllMajor.HasValue ? $"{dllMajor.Value}.0.0.0" : "custom",
                        PublicApiDirectory = full,
                        IsExactAbiMatch = !dllMajor.HasValue || dllMajor.Value == compiledApiMajor,
                        ResolutionSource = !string.IsNullOrWhiteSpace(explicitApiDir) ? "CliOverride" : "EnvOverride"
                    };
                }
            }

            // 2. Windows Registry lookup (prefers exact LTS API match, e.g. Portal V18/V19/V20 -> PublicAPI\V17)
            var candidates = ToCandidates(DiscoverInstallations());
            OpennessResolutionResult regMatch = OpennessVersionSelector.SelectBestCandidate(
                candidates,
                targetPortalMajor,
                compiledApiMajor);

            if (regMatch != null && regMatch.IsExactAbiMatch)
                return regMatch;

            // 3. Filesystem / _InstalledSW fallback (supports non-C: install paths)
            string portalRoot = FindPortalInstallRoot(targetPortalMajor);
            if (!string.IsNullOrWhiteSpace(portalRoot))
            {
                string ltsDir = Path.Combine(portalRoot, "PublicAPI", $"V{compiledApiMajor}");
                if (File.Exists(Path.Combine(ltsDir, "Siemens.Engineering.dll")))
                {
                    return new OpennessResolutionResult
                    {
                        TargetPortalMajor = targetPortalMajor,
                        CompiledApiMajor = compiledApiMajor,
                        ResolvedPortalVersionKey = $"{targetPortalMajor}.0",
                        ResolvedPublicApiVersion = $"{compiledApiMajor}.0.0.0",
                        PublicApiDirectory = ltsDir,
                        IsExactAbiMatch = true,
                        ResolutionSource = "InstallPathLts"
                    };
                }

                string nativeDir = Path.Combine(portalRoot, "PublicAPI", $"V{targetPortalMajor}");
                if (File.Exists(Path.Combine(nativeDir, "Siemens.Engineering.dll")))
                {
                    return new OpennessResolutionResult
                    {
                        TargetPortalMajor = targetPortalMajor,
                        CompiledApiMajor = compiledApiMajor,
                        ResolvedPortalVersionKey = $"{targetPortalMajor}.0",
                        ResolvedPublicApiVersion = $"{targetPortalMajor}.0.0.0",
                        PublicApiDirectory = nativeDir,
                        IsExactAbiMatch = targetPortalMajor == compiledApiMajor,
                        ResolutionSource = "InstallPathFallback"
                    };
                }
            }

            return regMatch;
        }

        public static string ResolvePublicApiDirectory(int majorVersion = 17, string explicitApiDir = null)
        {
            return ResolvePublicApi(majorVersion, explicitApiDir)?.PublicApiDirectory;
        }

        private static string FindPortalInstallRoot(int majorVersion)
        {
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    foreach (string sub in new[]
                    {
                        $@"{InstalledSwBasePath}\TIAP{majorVersion}\TIA_Opns",
                        $@"{InstalledSwBasePath}\TIAP{majorVersion}\STEP7",
                        $@"{InstalledSwBasePath}\TIAP{majorVersion}\Portal"
                    })
                    {
                        using (var key = hklm.OpenSubKey(sub))
                        {
                            string path = key?.GetValue("Path") as string;
                            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                                return path;
                        }
                    }
                }
            }
            catch { }

            string defaultRoot = $@"C:\Program Files\Siemens\Automation\Portal V{majorVersion}";
            return Directory.Exists(defaultRoot) ? defaultRoot : null;
        }

        private static int? TryReadAssemblyMajor(string dllPath)
        {
            try
            {
                return AssemblyName.GetAssemblyName(dllPath)?.Version?.Major;
            }
            catch
            {
                return null;
            }
        }

        private static List<OpennessApiCandidate> ToCandidates(List<OpennessInstallationInfo> installs)
        {
            return installs.Select(i => new OpennessApiCandidate
            {
                PortalVersionKey = i.PortalVersionKey,
                PublicApiVersion = i.PublicApiVersion,
                PublicApiDirectory = i.PublicApiDirectory,
                EngineeringDllPath = i.EngineeringDllPath
            }).ToList();
        }
    }
}
