using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Siemens.Engineering;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using TiaGen.Openness.Inspection;
using static TiaGen.Openness.Export.ExportHelpers;

namespace TiaGen.Openness.Export
{
    internal static class UnifiedHmiExporter
    {
        /// <summary>
        /// Reflection-based exporter for WinCC Unified (Siemens.Engineering.HmiUnified.HmiSoftware).
        /// Works across TIA V17/V18/V19 without requiring WinCC Unified assemblies at compile time.
        /// </summary>
        public static void ExportUnifiedHmiDevice(
            DiscoveredDevice disc,
            object hmi,
            ExportRequest request,
            string hmiRootAbs,
            string hmiRootRel,
            ExportedDeviceSummary devEntry,
            ExportIndexReport index,
            ToolResult result)
        {
            Directory.CreateDirectory(hmiRootAbs);
            Type t = hmi.GetType();

            // 1. Connections
            if (request.ExportHmiConnections)
            {
                var conns = t.GetProperty("Connections")?.GetValue(hmi, null) as IEnumerable;
                if (conns != null)
                {
                    var items = new List<Dictionary<string, object>>();
                    foreach (object c in conns)
                    {
                        var entry = ReadSimpleAttributes(c, new[]
                        {
                            "Name", "CommunicationDriver", "Partner", "Station", "Node", "Disabled", "Comment"
                        });
                        items.Add(entry);
                        index.Stats.ExportedHmiConnections++;
                    }
                    string path = Path.Combine(hmiRootAbs, "hmi-connections.json");
                    WriteJson(path, new Dictionary<string, object>
                    {
                        ["device"] = disc.Info.Name,
                        ["runtimeType"] = "WinCCUnified",
                        ["connections"] = items
                    });
                    devEntry.Files.Add($"{hmiRootRel}/hmi-connections.json");
                    result.Artifacts.Add(path);
                }
            }

            // 2. Tags & TagTables
            if (request.ExportHmiTags)
            {
                var tablesOut = new List<Dictionary<string, object>>();
                var tagTables = t.GetProperty("TagTables")?.GetValue(hmi, null) as IEnumerable;
                if (tagTables != null)
                {
                    foreach (object tbl in tagTables)
                    {
                        string tblName = GetPropString(tbl, "Name") ?? "TagTable";
                        index.Stats.ExportedHmiTagTables++;
                        var tagsOut = ExtractUnifiedTags(tbl.GetType().GetProperty("Tags")?.GetValue(tbl, null) as IEnumerable, index);
                        tablesOut.Add(new Dictionary<string, object>
                        {
                            ["name"] = tblName,
                            ["tags"] = tagsOut
                        });
                    }
                }

                // [ERROR HANDLING AND EDGE CASES] Include root-level Tags if exposed directly on HmiSoftware
                var rootTags = ExtractUnifiedTags(t.GetProperty("Tags")?.GetValue(hmi, null) as IEnumerable, index);
                if (rootTags.Count > 0 && tablesOut.Count == 0)
                {
                    index.Stats.ExportedHmiTagTables++;
                    tablesOut.Add(new Dictionary<string, object>
                    {
                        ["name"] = "DefaultTagTable",
                        ["tags"] = rootTags
                    });
                }

                string path = Path.Combine(hmiRootAbs, "hmi-tags.json");
                WriteJson(path, new Dictionary<string, object>
                {
                    ["device"] = disc.Info.Name,
                    ["runtimeType"] = "WinCCUnified",
                    ["tagTables"] = tablesOut
                });
                devEntry.Files.Add($"{hmiRootRel}/hmi-tags.json");
                result.Artifacts.Add(path);
            }

            // 3. Screens
            if (request.ExportHmiScreens)
            {
                var screens = t.GetProperty("Screens")?.GetValue(hmi, null) as IEnumerable;
                if (screens != null)
                {
                    var scrOut = new List<Dictionary<string, object>>();
                    foreach (object scr in screens)
                    {
                        var entry = ReadSimpleAttributes(scr, new[]
                        {
                            "Name", "ScreenNumber", "DisplayName", "Width", "Height"
                        });

                        var screenItems = scr.GetType().GetProperty("ScreenItems")?.GetValue(scr, null) as IEnumerable;
                        if (screenItems != null)
                        {
                            var itemList = new List<Dictionary<string, object>>();
                            foreach (object si in screenItems)
                            {
                                var siDict = ReadSimpleAttributes(si, new[] { "Name", "Text", "ProcessValue" });
                                siDict["type"] = si.GetType().Name;
                                itemList.Add(siDict);
                            }
                            entry["screenItemsCount"] = itemList.Count;
                            entry["screenItems"] = itemList;
                        }

                        scrOut.Add(entry);
                        index.Stats.ExportedHmiScreens++;
                    }

                    string path = Path.Combine(hmiRootAbs, "hmi-screens.json");
                    WriteJson(path, new Dictionary<string, object>
                    {
                        ["device"] = disc.Info.Name,
                        ["runtimeType"] = "WinCCUnified",
                        ["screens"] = scrOut
                    });
                    devEntry.Files.Add($"{hmiRootRel}/hmi-screens.json");
                    result.Artifacts.Add(path);
                }
            }

            // 4. Alarms (DiscreteAlarms + AnalogAlarms)
            if (request.ExportHmiAlarms)
            {
                var discrete = ExtractUnifiedAlarms(t.GetProperty("DiscreteAlarms")?.GetValue(hmi, null) as IEnumerable, "Discrete", index);
                var analog = ExtractUnifiedAlarms(t.GetProperty("AnalogAlarms")?.GetValue(hmi, null) as IEnumerable, "Analog", index);

                if (discrete.Count > 0 || analog.Count > 0)
                {
                    string path = Path.Combine(hmiRootAbs, "hmi-alarms.json");
                    WriteJson(path, new Dictionary<string, object>
                    {
                        ["device"] = disc.Info.Name,
                        ["runtimeType"] = "WinCCUnified",
                        ["discreteAlarms"] = discrete,
                        ["analogAlarms"] = analog
                    });
                    devEntry.Files.Add($"{hmiRootRel}/hmi-alarms.json");
                    result.Artifacts.Add(path);
                }
            }

            // 5. Scripts / ScriptModules
            if (request.ExportHmiScripts)
            {
                var scripts = (t.GetProperty("Scripts")?.GetValue(hmi, null)
                    ?? t.GetProperty("ScriptModules")?.GetValue(hmi, null)) as IEnumerable;
                if (scripts != null)
                {
                    var scriptOut = new List<Dictionary<string, object>>();
                    foreach (object sc in scripts)
                    {
                        var entry = ReadSimpleAttributes(sc, new[] { "Name", "GlobalDefinitionArea", "ScriptCode", "Code" });
                        scriptOut.Add(entry);
                        index.Stats.ExportedHmiScripts++;
                    }
                    if (scriptOut.Count > 0)
                    {
                        string path = Path.Combine(hmiRootAbs, "hmi-scripts.json");
                        WriteJson(path, new Dictionary<string, object>
                        {
                            ["device"] = disc.Info.Name,
                            ["runtimeType"] = "WinCCUnified",
                            ["scripts"] = scriptOut
                        });
                        devEntry.Files.Add($"{hmiRootRel}/hmi-scripts.json");
                        result.Artifacts.Add(path);
                    }
                }
            }

            // 6. TextLists
            if (request.ExportHmiTextLists)
            {
                var textLists = t.GetProperty("TextLists")?.GetValue(hmi, null) as IEnumerable;
                if (textLists != null)
                {
                    var tlOut = new List<Dictionary<string, object>>();
                    foreach (object tl in textLists)
                    {
                        tlOut.Add(ReadSimpleAttributes(tl, new[] { "Name", "Comment" }));
                        index.Stats.ExportedHmiTextLists++;
                    }
                    if (tlOut.Count > 0)
                    {
                        string path = Path.Combine(hmiRootAbs, "hmi-textlists.json");
                        WriteJson(path, new Dictionary<string, object>
                        {
                            ["device"] = disc.Info.Name,
                            ["runtimeType"] = "WinCCUnified",
                            ["textLists"] = tlOut
                        });
                        devEntry.Files.Add($"{hmiRootRel}/hmi-textlists.json");
                        result.Artifacts.Add(path);
                    }
                }
            }
        }

        private static List<Dictionary<string, object>> ExtractUnifiedTags(IEnumerable tags, ExportIndexReport index)
        {
            var list = new List<Dictionary<string, object>>();
            if (tags == null) return list;

            foreach (object tag in tags)
            {
                var entry = ReadSimpleAttributes(tag, new[]
                {
                    "Name", "DataType", "Connection", "PlcTag", "PlcName", "Address",
                    "AcquisitionCycle", "AcquisitionMode", "StartValue", "Comment"
                });
                list.Add(entry);
                index.Stats.ExportedHmiTags++;
            }
            return list;
        }

        private static List<Dictionary<string, object>> ExtractUnifiedAlarms(IEnumerable alarms, string kind, ExportIndexReport index)
        {
            var list = new List<Dictionary<string, object>>();
            if (alarms == null) return list;

            foreach (object al in alarms)
            {
                var entry = ReadSimpleAttributes(al, new[]
                {
                    "Name", "ID", "AlarmClass", "RaisedStateTag", "TriggerTag", "TriggerBit",
                    "Limit", "Condition", "EventText", "InfoText", "Priority"
                });
                entry["kind"] = kind;
                list.Add(entry);
                index.Stats.ExportedHmiAlarms++;
            }
            return list;
        }

        private static Dictionary<string, object> ReadSimpleAttributes(object obj, string[] candidateNames)
        {
            var dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (obj == null) return dict;

            Type t = obj.GetType();
            IEngineeringObject eng = obj as IEngineeringObject;

            foreach (string name in candidateNames)
            {
                object val = null;
                try
                {
                    PropertyInfo p = t.GetProperty(name);
                    if (p != null && p.GetIndexParameters().Length == 0)
                        val = p.GetValue(obj, null);
                }
                catch { }

                if (val == null && eng != null)
                {
                    try { val = eng.GetAttribute(name); } catch { }
                }

                if (val != null)
                {
                    object safe = SanitizeDriveValue(val);
                    string s = safe?.ToString();
                    if (!string.IsNullOrWhiteSpace(s))
                        dict[name] = safe;
                }
            }

            return dict;
        }
    }
}
