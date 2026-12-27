using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Export;

namespace TiaGen.Openness.Inspection
{
    /// <summary>Reflection-based HMI summaries (Classic and Unified).</summary>
    internal static class HmiTopologyReader
    {
        public static HmiTopologySummary BuildHmiTopology(object hmiSoftware, TopologyDepth depth)
        {
            Type swType = hmiSoftware.GetType();
            var info = new HmiTopologySummary
            {
                RuntimeType = swType.Name
            };

            bool isUnified = string.Equals(swType.Name, "HmiSoftware", StringComparison.OrdinalIgnoreCase) ||
                             (swType.FullName != null && swType.FullName.IndexOf("HmiUnified", StringComparison.OrdinalIgnoreCase) >= 0);

            if (isUnified)
            {
                return BuildUnifiedHmiTopology(hmiSoftware, info, depth);
            }

            try
            {
                object screenFolder = swType.GetProperty("ScreenFolder")?.GetValue(hmiSoftware, null);
                if (screenFolder != null)
                {
                    var screens = CollectNamesRecursive(screenFolder, "Screens", "Folders");
                    info.ScreensCount = screens.Count;
                    if (depth == TopologyDepth.Tree) info.Screens = screens;
                }

                object tplFolder = hmiSoftware.GetType().GetProperty("ScreenTemplateFolder")?.GetValue(hmiSoftware, null);
                if (tplFolder != null)
                    info.TemplatesCount = CountCollectionRecursive(tplFolder, "ScreenTemplates", "Folders");

                object popFolder = hmiSoftware.GetType().GetProperty("ScreenPopupFolder")?.GetValue(hmiSoftware, null);
                if (popFolder != null)
                    info.PopupsCount = CountCollectionRecursive(popFolder, "ScreenPopups", "Folders");

                object tagFolder = hmiSoftware.GetType().GetProperty("TagFolder")?.GetValue(hmiSoftware, null);
                if (tagFolder != null)
                {
                    var tables = CollectNamesRecursive(tagFolder, "TagTables", "Folders");
                    object defTable = tagFolder.GetType().GetProperty("DefaultTagTable")?.GetValue(tagFolder, null);
                    if (defTable != null)
                    {
                        string defName = defTable.GetType().GetProperty("Name")?.GetValue(defTable, null)?.ToString();
                        if (!string.IsNullOrEmpty(defName) && !tables.Contains(defName, StringComparer.OrdinalIgnoreCase))
                            tables.Insert(0, defName);
                    }
                    info.TagTablesCount = tables.Count;
                    if (depth == TopologyDepth.Tree) info.TagTables = tables;
                }

                object connections = hmiSoftware.GetType().GetProperty("Connections")?.GetValue(hmiSoftware, null);
                if (connections != null)
                {
                    var connNames = CollectDirectNames(connections);
                    info.ConnectionsCount = connNames.Count;
                    if (depth == TopologyDepth.Tree) info.Connections = connNames;
                }

                object scriptFolder = hmiSoftware.GetType().GetProperty("VBScriptFolder")?.GetValue(hmiSoftware, null);
                if (scriptFolder != null)
                {
                    var scripts = CollectNamesRecursive(scriptFolder, "VBScripts", "Folders");
                    info.ScriptsCount = scripts.Count;
                    if (depth == TopologyDepth.Tree) info.Scripts = scripts;
                }

                object textLists = hmiSoftware.GetType().GetProperty("TextLists")?.GetValue(hmiSoftware, null);
                if (textLists != null)
                    info.TextListsCount = GetCount(textLists);
            }
            catch
            {
                // [ERROR HANDLING AND EDGE CASES] Ignore optional HMI API differences across Classic vs Unified
            }

            return info;
        }

        private static HmiTopologySummary BuildUnifiedHmiTopology(object hmiSoftware, HmiTopologySummary info, TopologyDepth depth)
        {
            try
            {
                Type t = hmiSoftware.GetType();

                object screens = t.GetProperty("Screens")?.GetValue(hmiSoftware, null);
                if (screens != null)
                {
                    var scrNames = CollectDirectNames(screens);
                    info.ScreensCount = scrNames.Count;
                    if (depth == TopologyDepth.Tree) info.Screens = scrNames;
                }

                object tagTables = t.GetProperty("TagTables")?.GetValue(hmiSoftware, null);
                if (tagTables != null)
                {
                    var tblNames = CollectDirectNames(tagTables);
                    info.TagTablesCount = tblNames.Count;
                    if (depth == TopologyDepth.Tree) info.TagTables = tblNames;
                }

                object connections = t.GetProperty("Connections")?.GetValue(hmiSoftware, null);
                if (connections != null)
                {
                    var connNames = CollectDirectNames(connections);
                    info.ConnectionsCount = connNames.Count;
                    if (depth == TopologyDepth.Tree) info.Connections = connNames;
                }

                object scripts = t.GetProperty("Scripts")?.GetValue(hmiSoftware, null)
                    ?? t.GetProperty("ScriptModules")?.GetValue(hmiSoftware, null);
                if (scripts != null)
                {
                    var scriptNames = CollectDirectNames(scripts);
                    info.ScriptsCount = scriptNames.Count;
                    if (depth == TopologyDepth.Tree) info.Scripts = scriptNames;
                }

                object textLists = t.GetProperty("TextLists")?.GetValue(hmiSoftware, null);
                if (textLists != null)
                    info.TextListsCount = GetCount(textLists);

                int alarmCount = 0;
                object dAlarms = t.GetProperty("DiscreteAlarms")?.GetValue(hmiSoftware, null);
                object aAlarms = t.GetProperty("AnalogAlarms")?.GetValue(hmiSoftware, null);
                if (dAlarms != null || aAlarms != null)
                {
                    if (dAlarms != null) alarmCount += GetCount(dAlarms);
                    if (aAlarms != null) alarmCount += GetCount(aAlarms);
                    info.AlarmsCount = alarmCount;
                }
            }
            catch
            {
                // [ERROR HANDLING AND EDGE CASES] Ignore optional WinCC Unified API differences across TIA versions
            }

            return info;
        }

        private static List<string> CollectDirectNames(object collection)
        {
            var names = new List<string>();
            if (collection is IEnumerable en)
            {
                foreach (object obj in en)
                {
                    string n = obj?.GetType().GetProperty("Name")?.GetValue(obj, null)?.ToString();
                    if (!string.IsNullOrEmpty(n))
                        names.Add(n);
                }
            }
            return names;
        }

        private static List<string> CollectNamesRecursive(object folder, string itemsProp, string subFoldersProp, string prefix = "")
        {
            var list = new List<string>();
            var items = folder.GetType().GetProperty(itemsProp)?.GetValue(folder, null) as IEnumerable;
            if (items != null)
            {
                foreach (object item in items)
                {
                    string n = item?.GetType().GetProperty("Name")?.GetValue(item, null)?.ToString();
                    if (!string.IsNullOrEmpty(n))
                        list.Add(string.IsNullOrEmpty(prefix) ? n : $"{prefix}/{n}");
                }
            }

            var subs = folder.GetType().GetProperty(subFoldersProp)?.GetValue(folder, null) as IEnumerable;
            if (subs != null)
            {
                foreach (object sub in subs)
                {
                    string subName = sub?.GetType().GetProperty("Name")?.GetValue(sub, null)?.ToString() ?? "Folder";
                    string next = string.IsNullOrEmpty(prefix) ? subName : $"{prefix}/{subName}";
                    list.AddRange(CollectNamesRecursive(sub, itemsProp, subFoldersProp, next));
                }
            }
            return list;
        }

        private static int CountCollectionRecursive(object folder, string itemsProp, string subFoldersProp)
        {
            int total = 0;
            object items = folder.GetType().GetProperty(itemsProp)?.GetValue(folder, null);
            if (items != null) total += GetCount(items);

            var subs = folder.GetType().GetProperty(subFoldersProp)?.GetValue(folder, null) as IEnumerable;
            if (subs != null)
            {
                foreach (object sub in subs)
                    total += CountCollectionRecursive(sub, itemsProp, subFoldersProp);
            }
            return total;
        }

        private static int GetCount(object collection)
        {
            object countObj = collection.GetType().GetProperty("Count")?.GetValue(collection, null);
            if (countObj is int c) return c;
            if (collection is IEnumerable en)
            {
                int n = 0;
                foreach (var _ in en) n++;
                return n;
            }
            return 0;
        }
    }
}
