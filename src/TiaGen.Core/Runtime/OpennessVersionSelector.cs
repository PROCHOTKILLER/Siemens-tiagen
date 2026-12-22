using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace TiaGen.Core.Runtime
{
    public sealed class OpennessApiCandidate
    {
        public string PortalVersionKey { get; set; }
        public string PublicApiVersion { get; set; }
        public string PublicApiDirectory { get; set; }
        public string EngineeringDllPath { get; set; }
    }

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

    /// <summary>
    /// Pure, cross-platform helper for selecting the ABI-compatible Siemens Openness PublicAPI folder
    /// across TIA Portal V17, V18, V19, and V20 (leveraging Siemens LTS PublicAPI\V17 inside V18-V20).
    /// </summary>
    public static class OpennessVersionSelector
    {
        public const int MinSupportedMajor = 17;
        public const int MaxSupportedMajor = 20;

        private static readonly Regex ManifestMajorVersionRegex = new Regex(
            @"""majorVersion""\s*:\s*(1[7-9]|20)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static int? ParseMajorVersion(string versionKey)
        {
            if (string.IsNullOrWhiteSpace(versionKey)) return null;
            string cleaned = versionKey.Trim().TrimStart('V', 'v');
            string first = cleaned.Split('.')[0];
            return int.TryParse(first, out int major) ? (int?)major : null;
        }

        public static List<int> GetInstalledSupportedMajors(IEnumerable<OpennessApiCandidate> candidates)
        {
            var set = new SortedSet<int>();
            foreach (var c in candidates ?? Enumerable.Empty<OpennessApiCandidate>())
            {
                int? major = ParseMajorVersion(c?.PortalVersionKey);
                if (major.HasValue && major.Value >= MinSupportedMajor && major.Value <= MaxSupportedMajor)
                    set.Add(major.Value);
            }
            return set.ToList();
        }

        public static bool HasVersionOrHigher(IEnumerable<OpennessApiCandidate> candidates, int minMajor)
        {
            foreach (var c in candidates ?? Enumerable.Empty<OpennessApiCandidate>())
            {
                int? major = ParseMajorVersion(c?.PortalVersionKey);
                if (major.HasValue && major.Value >= minMajor)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Selects the best PublicAPI candidate for a target TIA Portal major version (17-20)
        /// given the compiled Siemens.Engineering assembly major version (typically 17).
        /// </summary>
        public static OpennessResolutionResult SelectBestCandidate(
            IEnumerable<OpennessApiCandidate> candidates,
            int targetPortalMajor,
            int compiledApiMajor)
        {
            var forPortal = (candidates ?? Enumerable.Empty<OpennessApiCandidate>())
                .Where(c => c != null &&
                            !string.IsNullOrWhiteSpace(c.PublicApiDirectory) &&
                            ParseMajorVersion(c.PortalVersionKey) == targetPortalMajor)
                .ToList();

            if (forPortal.Count == 0)
                return null;

            // 1. Exact ABI match (e.g. Portal V18/V19/V20 -> PublicAPI\V17 when compiled against V17)
            var exactMatch = forPortal
                .Where(c => ParseMajorVersion(c.PublicApiVersion) == compiledApiMajor)
                .OrderByDescending(c => ParseComparableVersion(c.PublicApiVersion))
                .FirstOrDefault();

            if (exactMatch != null)
            {
                return new OpennessResolutionResult
                {
                    TargetPortalMajor = targetPortalMajor,
                    CompiledApiMajor = compiledApiMajor,
                    ResolvedPortalVersionKey = exactMatch.PortalVersionKey,
                    ResolvedPublicApiVersion = exactMatch.PublicApiVersion,
                    PublicApiDirectory = exactMatch.PublicApiDirectory,
                    IsExactAbiMatch = true,
                    ResolutionSource = "Registry"
                };
            }

            // 2. Fallback to highest API available in that Portal installation (ABI mismatch flagged)
            var fallback = forPortal
                .OrderByDescending(c => ParseComparableVersion(c.PublicApiVersion))
                .First();

            return new OpennessResolutionResult
            {
                TargetPortalMajor = targetPortalMajor,
                CompiledApiMajor = compiledApiMajor,
                ResolvedPortalVersionKey = fallback.PortalVersionKey,
                ResolvedPublicApiVersion = fallback.PublicApiVersion,
                PublicApiDirectory = fallback.PublicApiDirectory,
                IsExactAbiMatch = false,
                ResolutionSource = "RegistryFallback"
            };
        }

        public static int? InferMajorVersionFromManifestJson(string jsonText)
        {
            if (string.IsNullOrWhiteSpace(jsonText)) return null;
            Match m = ManifestMajorVersionRegex.Match(jsonText);
            return m.Success && int.TryParse(m.Groups[1].Value, out int ver) ? (int?)ver : null;
        }

        public static int? InferMajorVersionFromPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string ext = Path.GetExtension(path);
            if (string.IsNullOrWhiteSpace(ext)) return null;
            Match m = Regex.Match(ext, @"^\.(?:ap|zap|al|zal)(1[7-9]|20)$", RegexOptions.IgnoreCase);
            return m.Success && int.TryParse(m.Groups[1].Value, out int ver) ? (int?)ver : null;
        }

        private static Version ParseComparableVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new Version(0, 0);
            string cleaned = raw.Trim().TrimStart('V', 'v');
            if (Version.TryParse(cleaned, out Version v)) return v;
            if (int.TryParse(cleaned, out int major)) return new Version(major, 0);
            return new Version(0, 0);
        }
    }
}
