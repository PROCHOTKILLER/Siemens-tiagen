using System.Collections;
using System.Collections.Generic;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using Siemens.Engineering.SW.Units;
using TiaGen.Core.Export;

namespace TiaGen.Openness.Inspection
{
    internal static class PlcTopologyReader
    {
        public static PlcTopologySummary BuildPlcTopology(PlcSoftware plc, TopologyDepth depth)
        {
            var summary = new PlcTopologySummary();
            if (depth == TopologyDepth.Tree)
            {
                summary.Blocks = new List<BlockRefInfo>();
                summary.Types = new List<string>();
                summary.TechnologyObjects = new List<string>();
            }

            CollectBlockGroupTopology(plc.BlockGroup, string.Empty, summary, depth);
            CollectTypeGroupTopology(plc.TypeGroup, string.Empty, summary, depth);
            CollectTagTableGroupTopology(plc.TagTableGroup, string.Empty, summary);

            // [INTENT AND RATIONALE] Technology objects (via reflection for maximum V17+ compatibility across S7-1200/S7-1500)
            var toNames = EnumerateTechnologyObjectNames(plc);
            summary.TechnologyObjectsCount = toNames.Count;
            if (depth == TopologyDepth.Tree)
                summary.TechnologyObjects = toNames;

            summary.SoftwareUnits = ReadSoftwareUnitNames(plc);
            return summary;
        }

        /// <summary>Names of all software units, or an empty list when the CPU does not support them.</summary>
        public static List<string> ReadSoftwareUnitNames(PlcSoftware plc)
        {
            var names = new List<string>();
            PlcUnitProvider provider = plc.GetService<PlcUnitProvider>();
            if (provider == null) return names;

            foreach (PlcUnit unit in provider.UnitGroup.Units)
                names.Add(unit.Name);

            // [INTENT AND RATIONALE] Safety units exist since V18. The program is compiled against V17, so they are read by reflection.
            object safetyUnits = provider.UnitGroup.GetType().GetProperty("SafetyUnits")?.GetValue(provider.UnitGroup, null);
            if (safetyUnits is IEnumerable units)
            {
                foreach (object unit in units)
                    names.Add(unit.GetType().GetProperty("Name")?.GetValue(unit, null)?.ToString() ?? "SafetyUnit");
            }

            return names;
        }

        public static List<string> EnumerateTechnologyObjectNames(PlcSoftware plc)
        {
            var names = new List<string>();
            object toGroup = plc.GetType().GetProperty("TechnologicalObjectGroup")?.GetValue(plc, null);
            if (toGroup == null) return names;

            CollectTechnologyObjectNamesRecursive(toGroup, string.Empty, names);
            return names;
        }

        private static void CollectBlockGroupTopology(PlcBlockGroup group, string path, PlcTopologySummary summary, TopologyDepth depth)
        {
            int count = group.Blocks.Count;
            if (count > 0)
            {
                summary.TotalBlocks += count;
                summary.BlockGroups.Add(new FolderCountInfo
                {
                    Path = string.IsNullOrEmpty(path) ? "(root)" : path,
                    Count = count
                });
            }

            if (depth == TopologyDepth.Tree)
            {
                foreach (PlcBlock b in group.Blocks)
                {
                    summary.Blocks.Add(new BlockRefInfo
                    {
                        Path = string.IsNullOrEmpty(path) ? b.Name : $"{path}/{b.Name}",
                        Name = b.Name,
                        Language = b.ProgrammingLanguage.ToString(),
                        Number = b.Number
                    });
                }
            }

            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(path) ? sub.Name : $"{path}/{sub.Name}";
                CollectBlockGroupTopology(sub, next, summary, depth);
            }
        }

        private static void CollectTypeGroupTopology(PlcTypeGroup group, string path, PlcTopologySummary summary, TopologyDepth depth)
        {
            int count = group.Types.Count;
            if (count > 0)
            {
                summary.TotalTypes += count;
                summary.TypeGroups.Add(new FolderCountInfo
                {
                    Path = string.IsNullOrEmpty(path) ? "(root)" : path,
                    Count = count
                });
            }

            if (depth == TopologyDepth.Tree)
            {
                foreach (PlcType t in group.Types)
                {
                    summary.Types.Add(string.IsNullOrEmpty(path) ? t.Name : $"{path}/{t.Name}");
                }
            }

            foreach (PlcTypeUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(path) ? sub.Name : $"{path}/{sub.Name}";
                CollectTypeGroupTopology(sub, next, summary, depth);
            }
        }

        private static void CollectTagTableGroupTopology(PlcTagTableGroup group, string path, PlcTopologySummary summary)
        {
            foreach (PlcTagTable table in group.TagTables)
            {
                int tagCount = table.Tags.Count;
                int constCount = table.UserConstants.Count;
                summary.TotalTagTables++;
                summary.TotalTags += tagCount;
                summary.TagTables.Add(new TagTableCountInfo
                {
                    Name = table.Name,
                    Group = path,
                    TagCount = tagCount,
                    ConstantCount = constCount
                });
            }

            foreach (PlcTagTableUserGroup sub in group.Groups)
            {
                string next = string.IsNullOrEmpty(path) ? sub.Name : $"{path}/{sub.Name}";
                CollectTagTableGroupTopology(sub, next, summary);
            }
        }

        private static void CollectTechnologyObjectNamesRecursive(object group, string path, List<string> names)
        {
            var items = group.GetType().GetProperty("TechnologicalObjects")?.GetValue(group, null) as IEnumerable;
            if (items != null)
            {
                foreach (object to in items)
                {
                    string n = to.GetType().GetProperty("Name")?.GetValue(to, null)?.ToString();
                    if (!string.IsNullOrEmpty(n))
                        names.Add(string.IsNullOrEmpty(path) ? n : $"{path}/{n}");
                }
            }

            var subGroups = group.GetType().GetProperty("Groups")?.GetValue(group, null) as IEnumerable;
            if (subGroups != null)
            {
                foreach (object sub in subGroups)
                {
                    string subName = sub.GetType().GetProperty("Name")?.GetValue(sub, null)?.ToString() ?? "Group";
                    string next = string.IsNullOrEmpty(path) ? subName : $"{path}/{subName}";
                    CollectTechnologyObjectNamesRecursive(sub, next, names);
                }
            }
        }
    }
}
