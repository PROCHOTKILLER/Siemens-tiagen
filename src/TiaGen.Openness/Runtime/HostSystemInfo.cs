using System;
using Microsoft.Win32;

namespace TiaGen.Openness.Runtime
{
    /// <summary>Reads the Windows and .NET Framework versions of this machine from the registry.</summary>
    internal static class HostSystemInfo
    {
        private const string WindowsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        private const string DotNetKey = @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full";

        /// <summary>
        /// True for Windows 7 and Server 2008 R2 (6.1) or older. Newer versions report at least 6.2 to a program
        /// without a compatibility manifest, so this comparison is safe although the exact number is not.
        /// </summary>
        public static bool IsWindows7OrOlder => Environment.OSVersion.Version < new Version(6, 2);

        /// <summary>Product name and build, e.g. "Windows 7 Professional (build 7601)".</summary>
        public static string GetWindowsVersion()
        {
            string name = ReadLocalMachine(WindowsKey, "ProductName") as string;
            string build = ReadLocalMachine(WindowsKey, "CurrentBuild") as string;
            return string.IsNullOrWhiteSpace(name) ? Environment.OSVersion.VersionString : $"{name} (build {build ?? "unknown"})";
        }

        /// <summary>Returns null when the value does not exist, which means a version older than 4.5.</summary>
        public static int? GetDotNetFrameworkRelease() => ReadLocalMachine(DotNetKey, "Release") as int?;

        private static object ReadLocalMachine(string subKey, string valueName)
        {
            using (RegistryKey hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey key = hive.OpenSubKey(subKey))
            {
                return key?.GetValue(valueName);
            }
        }
    }
}
