using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace TiaGen.Openness.Runtime
{
    public sealed class WhitelistStatus
    {
        public int TiaMajorVersion { get; set; }
        public string ExecutablePath { get; set; }
        public string ExpectedHash { get; set; }
        public string ExpectedDateModifiedUtc { get; set; }
        public string RegisteredHash { get; set; }
        public string RegisteredDateModifiedUtc { get; set; }
        public bool IsValid =>
            string.Equals(ExpectedHash, RegisteredHash, StringComparison.Ordinal) &&
            string.Equals(ExpectedDateModifiedUtc, RegisteredDateModifiedUtc, StringComparison.Ordinal);
    }

    public static class WhitelistManager
    {
        public static (string hashBase64, string dateUtc) ComputeFingerprint(string exePath)
        {
            string fullPath = Path.GetFullPath(exePath);
            var fi = new FileInfo(fullPath);
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(fullPath))
            {
                string hash = Convert.ToBase64String(sha.ComputeHash(stream));
                // Must use InvariantCulture so '/' is never replaced by '.' on Polish/German Windows locales
                string date = fi.LastWriteTimeUtc.ToString("yyyy/MM/dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                return (hash, date);
            }
        }

        public static WhitelistStatus CheckStatus(string exePath, int majorVersion = 17)
        {
            string fullPath = Path.GetFullPath(exePath);
            string exeName = Path.GetFileName(fullPath);
            var (hash, date) = ComputeFingerprint(fullPath);

            var status = new WhitelistStatus
            {
                TiaMajorVersion = majorVersion,
                ExecutablePath = fullPath,
                ExpectedHash = hash,
                ExpectedDateModifiedUtc = date
            };

            string regPath = $@"SOFTWARE\Siemens\Automation\Openness\{majorVersion}.0\Whitelist\{exeName}\Entry";
            using (var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(regPath))
            {
                if (key != null)
                {
                    status.RegisteredHash = key.GetValue("FileHash") as string;
                    status.RegisteredDateModifiedUtc = key.GetValue("DateModified") as string;
                }
            }
            return status;
        }

        /// <summary>Requires Administrator privileges to write under HKLM.</summary>
        public static WhitelistStatus WriteWhitelistEntry(string exePath, int majorVersion = 17)
        {
            string fullPath = Path.GetFullPath(exePath);
            string exeName = Path.GetFileName(fullPath);
            var (hash, date) = ComputeFingerprint(fullPath);

            string regPath = $@"SOFTWARE\Siemens\Automation\Openness\{majorVersion}.0\Whitelist\{exeName}\Entry";
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var key = hklm.CreateSubKey(regPath))
            {
                if (key == null)
                    throw new UnauthorizedAccessException("Failed to create registry key: HKLM\\" + regPath);

                key.SetValue("Path", fullPath, RegistryValueKind.String);
                key.SetValue("DateModified", date, RegistryValueKind.String);
                key.SetValue("FileHash", hash, RegistryValueKind.String);
            }

            return CheckStatus(fullPath, majorVersion);
        }

        public static List<WhitelistStatus> WriteWhitelistEntries(string exePath, IEnumerable<int> majorVersions)
        {
            var results = new List<WhitelistStatus>();
            foreach (int ver in majorVersions)
            {
                results.Add(WriteWhitelistEntry(exePath, ver));
            }
            return results;
        }
    }
}
