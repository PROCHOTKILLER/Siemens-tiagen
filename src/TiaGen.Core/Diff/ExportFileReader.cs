using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Diff
{
    /// <summary>
    /// Reads the files of one export directory. A file that was not exported yields an empty result;
    /// a file that exists but cannot be understood is added to the problem list.
    /// </summary>
    internal sealed class ExportFileReader
    {
        private static readonly HashSet<string> VolatileJsonKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ExportedAtUtc", "OutputDirectory", "ProjectPath", "ToolVersion", "Created"
        };

        private static readonly Regex VolatileXmlCreatedRegex = new Regex(
            @"<Created>[^<]*</Created>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly string _side;
        private readonly List<string> _problems;

        /// <param name="rootDir">Absolute path of the export directory.</param>
        /// <param name="side">Prefix used in problem messages.</param>
        /// <param name="problems">Receives one message per file that could not be read.</param>
        internal ExportFileReader(string rootDir, string side, List<string> problems)
        {
            _side = side;
            _problems = problems;
            Files = EnumerateRelativeFiles(rootDir);
        }

        /// <summary>Relative path (with '/') to absolute path.</summary>
        internal Dictionary<string, string> Files { get; }

        internal string FindFile(string rel) => Files.TryGetValue(rel, out string file) ? file : null;

        internal string TryReadProjectName()
        {
            string name = null;
            ReadJson("index.json", root => name = RequireObject(root).Value<string>("ProjectName"), out _);
            return name;
        }

        internal Dictionary<string, JObject> ReadHardwareDevices(string rel, out bool unreadable)
        {
            var result = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            ReadJson(rel, root =>
            {
                // [ERROR HANDLING AND EDGE CASES] The exporter writes camelCase keys, so the lookup ignores case.
                if (!(RequireObject(root).GetValue("devices", StringComparison.OrdinalIgnoreCase) is JArray arr))
                    throw new FormatException(TextFormat.Format(CoreText.Diff_ExpectedArrayMissing, "devices"));

                foreach (var item in arr.OfType<JObject>())
                {
                    string name = item.GetValue("Name", StringComparison.OrdinalIgnoreCase)?.Value<string>();
                    if (!string.IsNullOrWhiteSpace(name))
                        result[name] = item;
                }
            }, out unreadable);
            return result;
        }

        internal Dictionary<string, JObject> ReadNamedSummaryItems(string rel, out bool unreadable)
        {
            var map = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            ReadJson(rel, root =>
            {
                JArray items = root as JArray ?? RequireArray(root, "blocks", "Blocks", "types", "Types");

                foreach (var obj in items.OfType<JObject>())
                {
                    string name = obj.Value<string>("Name") ?? obj.Value<string>("name");
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    string group = obj.Value<string>("Group") ?? obj.Value<string>("group") ?? obj.Value<string>("FolderPath") ?? "";
                    string key = string.IsNullOrWhiteSpace(group) ? name : $"{group}/{name}";
                    map[key] = obj;
                }
            }, out unreadable);
            return map;
        }

        internal Dictionary<string, string> ReadPlcTags(string rel, out bool unreadable)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ReadJson(rel, root =>
            {
                JArray tables = root as JArray ?? RequireArray(root, "tagTables", "TagTables");

                foreach (var tbl in tables.OfType<JObject>())
                {
                    string tblName = tbl.Value<string>("Name") ?? tbl.Value<string>("name") ?? "Default";
                    JArray tags = tbl["Tags"] as JArray ?? tbl["tags"] as JArray;
                    if (tags != null)
                    {
                        foreach (var tag in tags.OfType<JObject>())
                        {
                            string name = tag.Value<string>("Name") ?? tag.Value<string>("name");
                            if (string.IsNullOrWhiteSpace(name)) continue;
                            string dt = tag.Value<string>("DataType") ?? tag.Value<string>("dataType") ?? "";
                            string addr = tag.Value<string>("Address") ?? tag.Value<string>("LogicalAddress") ?? tag.Value<string>("address") ?? "";
                            map[$"{tblName}/{name}"] = $"{dt} @ {addr}".Trim();
                        }
                    }

                    JArray consts = tbl["Constants"] as JArray ?? tbl["constants"] as JArray;
                    if (consts != null)
                    {
                        foreach (var c in consts.OfType<JObject>())
                        {
                            string name = c.Value<string>("Name") ?? c.Value<string>("name");
                            if (string.IsNullOrWhiteSpace(name)) continue;
                            string dt = c.Value<string>("DataType") ?? c.Value<string>("dataType") ?? "";
                            string val = c.Value<string>("Value") ?? c.Value<string>("value") ?? "";
                            map[$"{tblName}/const:{name}"] = $"{dt} = {val}".Trim();
                        }
                    }
                }
            }, out unreadable);
            return map;
        }

        internal Dictionary<string, string> ReadHmiTags(string rel, out bool unreadable)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ReadJson(rel, root =>
            {
                JArray tables = RequireArray(root, "tagTables", "TagTables");

                foreach (var tbl in tables.OfType<JObject>())
                {
                    string tblName = tbl.Value<string>("Name") ?? tbl.Value<string>("name") ?? "Default";
                    JArray tags = tbl["Tags"] as JArray ?? tbl["tags"] as JArray;
                    if (tags == null) continue;

                    foreach (var tag in tags.OfType<JObject>())
                    {
                        string name = tag.Value<string>("Name") ?? tag.Value<string>("name");
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        string dt = tag.Value<string>("DataType") ?? tag.Value<string>("dataType") ?? "";
                        string conn = tag.Value<string>("Connection") ?? tag.Value<string>("connection") ?? "internal";
                        string plcTag = tag.Value<string>("PlcTag") ?? tag.Value<string>("plcTag") ?? "";
                        map[$"{tblName}/{name}"] = string.IsNullOrEmpty(plcTag) ? $"{dt} ({conn})" : $"{dt} ({conn} -> {plcTag})";
                    }
                }
            }, out unreadable);
            return map;
        }

        internal Dictionary<string, string> ReadDriveParams(string rel, out bool unreadable)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            ReadJson(rel, root =>
            {
                JArray dos = RequireArray(root, "driveObjects", "DriveObjects");

                foreach (var dObj in dos.OfType<JObject>())
                {
                    string doName = dObj.Value<string>("Name") ?? dObj.Value<string>("name") ?? "DO";
                    JArray parms = dObj["Parameters"] as JArray ?? dObj["parameters"] as JArray;
                    if (parms == null) continue;

                    foreach (var p in parms.OfType<JObject>())
                    {
                        string pName = p.Value<string>("Name") ?? p.Value<string>("name") ?? p.Value<string>("Number");
                        if (string.IsNullOrWhiteSpace(pName)) continue;
                        string val = p["Value"]?.ToString() ?? p["value"]?.ToString() ?? "";
                        string unit = p.Value<string>("Unit") ?? p.Value<string>("unit") ?? "";
                        map[$"{doName}/{pName}"] = string.IsNullOrEmpty(unit) ? val : $"{val} {unit}";
                    }
                }
            }, out unreadable);
            return map;
        }

        /// <summary>Lines of a text artifact with volatile metadata and line-ending differences removed.</summary>
        internal static string[] ReadNormalizedLines(string filePath)
        {
            string content = File.ReadAllText(filePath, Encoding.UTF8);
            string ext = Path.GetExtension(filePath);

            if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    JToken tok = JToken.Parse(content);
                    content = NormalizeJToken(tok).ToString(Formatting.Indented);
                }
                catch (JsonException)
                {
                    // [ERROR HANDLING AND EDGE CASES] Not valid JSON: still comparable as plain text.
                }
            }
            else if (string.Equals(ext, ".xml", StringComparison.OrdinalIgnoreCase))
            {
                content = VolatileXmlCreatedRegex.Replace(content, "<Created />");
            }

            content = content.Replace("\r\n", "\n").Replace("\r", "\n");
            return content.Split('\n');
        }

        /// <summary>Copy of a token with sorted properties and without volatile keys.</summary>
        internal static JToken NormalizeJToken(JToken token)
        {
            if (token is JObject obj)
            {
                var copy = new JObject();
                foreach (var prop in obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (VolatileJsonKeys.Contains(prop.Name))
                        continue;
                    copy[prop.Name] = NormalizeJToken(prop.Value);
                }
                return copy;
            }

            if (token is JArray arr)
            {
                var copy = new JArray();
                foreach (var item in arr)
                    copy.Add(NormalizeJToken(item));
                return copy;
            }

            return token.DeepClone();
        }

        private void ReadJson(string rel, Action<JToken> consume, out bool unreadable)
        {
            unreadable = false;
            string file = FindFile(rel);
            if (file == null) return;

            try
            {
                consume(JToken.Parse(File.ReadAllText(file, Encoding.UTF8)));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is InvalidCastException || ex is ArgumentException || ex is FormatException)
            {
                unreadable = true;
                _problems.Add($"{_side}/{rel}: {ex.Message}");
            }
        }

        private static JObject RequireObject(JToken root)
        {
            return root as JObject ?? throw new FormatException(CoreText.Diff_ExpectedObject);
        }

        private static JArray RequireArray(JToken root, params string[] keys)
        {
            JObject obj = RequireObject(root);
            foreach (string key in keys)
            {
                if (obj[key] is JArray arr)
                    return arr;
            }
            throw new FormatException(TextFormat.Format(CoreText.Diff_ExpectedArrayMissing, keys[0]));
        }

        private static Dictionary<string, string> EnumerateRelativeFiles(string rootDir)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(rootDir, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(rootDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace('\\', '/');
                map[rel] = file;
            }
            return map;
        }
    }
}
