using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TiaGen.Core.Export
{
    public static class ExportSelector
    {
        public static void NormalizeScopes(ExportRequest req)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));

            bool anyExplicit =
                req.ExportHardware ||
                req.ExportPlcTags ||
                req.ExportPlcTypes ||
                req.ExportProgramBlocks ||
                req.ExportTechnologyObjects ||
                req.ExportHmiTags ||
                req.ExportHmiConnections ||
                req.ExportHmiScreens ||
                req.ExportHmiScripts ||
                req.ExportHmiTextLists ||
                req.ExportHmiAlarms ||
                req.ExportDriveParams ||
                req.ExportCax ||
                req.ExportGraphics;

            if (req.AllScopes || !anyExplicit)
            {
                req.ExportHardware = true;
                req.ExportPlcTags = true;
                req.ExportPlcTypes = true;
                req.ExportProgramBlocks = true;
                req.ExportTechnologyObjects = true;
                req.ExportHmiTags = true;
                req.ExportHmiConnections = true;
                req.ExportHmiScreens = true;
                req.ExportHmiScripts = true;
                req.ExportHmiTextLists = true;
                req.ExportHmiAlarms = true;
                req.ExportDriveParams = true;
                req.ExportGraphics = true;
            }
        }

        public static List<string> GetActiveScopeNames(ExportRequest req)
        {
            var scopes = new List<string>();
            if (req.ExportHardware) scopes.Add("hardware");
            if (req.ExportPlcTags) scopes.Add("plc-tags");
            if (req.ExportPlcTypes) scopes.Add("plc-types");
            if (req.ExportProgramBlocks) scopes.Add("program-blocks");
            if (req.ExportTechnologyObjects) scopes.Add("technology-objects");
            if (req.ExportHmiTags) scopes.Add("hmi-tags");
            if (req.ExportHmiConnections) scopes.Add("hmi-connections");
            if (req.ExportHmiScreens) scopes.Add("hmi-screens");
            if (req.ExportHmiScripts) scopes.Add("hmi-scripts");
            if (req.ExportHmiTextLists) scopes.Add("hmi-textlists");
            if (req.ExportHmiAlarms) scopes.Add("hmi-alarms");
            if (req.ExportDriveParams) scopes.Add("drive-params");
            if (req.ExportCax) scopes.Add("cax");
            if (req.ExportGraphics) scopes.Add("graphics");
            return scopes;
        }

        public static List<string> SplitPatterns(IEnumerable<string> rawValues)
        {
            var result = new List<string>();
            if (rawValues == null) return result;

            foreach (string raw in rawValues)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                foreach (string part in raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string trimmed = part.Trim();
                    if (!string.IsNullOrEmpty(trimmed))
                        result.Add(trimmed);
                }
            }
            return result;
        }

        public static bool MatchesDevice(DeviceTopologyInfo device, ExportRequest req)
        {
            if (device == null || req == null) return false;

            if (req.Roles != null && req.Roles.Count > 0)
            {
                bool roleOk = req.Roles.Any(r => string.Equals(r, device.Role, StringComparison.OrdinalIgnoreCase));
                if (!roleOk) return false;
            }

            if (req.GroupPatterns != null && req.GroupPatterns.Count > 0)
            {
                string normGroup = NormalizePath(device.Group);
                bool groupOk = req.GroupPatterns.Any(p => PathMatches(normGroup, p));
                if (!groupOk) return false;
            }

            if (req.DevicePatterns != null && req.DevicePatterns.Count > 0)
            {
                string devName = device.Name ?? string.Empty;
                bool nameOk = req.DevicePatterns.Any(p => WildcardMatch(devName, p));
                if (!nameOk) return false;
            }

            return true;
        }

        public static bool MatchesBlock(string groupPath, string blockName, ExportRequest req)
        {
            if (req == null) return true;

            string normGroup = NormalizePath(groupPath);
            string fullPath = string.IsNullOrEmpty(normGroup) ? (blockName ?? string.Empty) : $"{normGroup}/{blockName}";

            if (req.BlockGroupPatterns != null && req.BlockGroupPatterns.Count > 0)
            {
                bool groupOk = req.BlockGroupPatterns.Any(p => PathMatches(normGroup, p));
                if (!groupOk) return false;
            }

            if (req.BlockPatterns != null && req.BlockPatterns.Count > 0)
            {
                bool blockOk = req.BlockPatterns.Any(p =>
                    WildcardMatch(blockName ?? string.Empty, p) ||
                    WildcardMatch(fullPath, p));
                if (!blockOk) return false;
            }

            return true;
        }

        public static bool PathMatches(string normalizedPath, string rawPattern)
        {
            string pattern = NormalizePath(rawPattern);
            if (string.IsNullOrEmpty(pattern)) return string.IsNullOrEmpty(normalizedPath);

            if (pattern.IndexOf('*') >= 0 || pattern.IndexOf('?') >= 0)
            {
                return WildcardMatch(normalizedPath, pattern);
            }

            if (string.Equals(normalizedPath, pattern, StringComparison.OrdinalIgnoreCase))
                return true;

            return normalizedPath.StartsWith(pattern + "/", StringComparison.OrdinalIgnoreCase);
        }

        public static bool WildcardMatch(string input, string pattern)
        {
            if (pattern == null) return false;
            input = input ?? string.Empty;

            if (pattern == "*") return true;

            string regexPattern = "^" + Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            return Regex.IsMatch(input, regexPattern, RegexOptions.IgnoreCase);
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            return path.Replace('\\', '/').Trim().Trim('/');
        }
    }
}
