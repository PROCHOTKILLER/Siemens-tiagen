using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.TechnologicalObjects;
using Siemens.Engineering.SW.Types;
using TiaGen.Core.Planning;

namespace TiaGen.Openness.Executors
{
    /// <summary>Finds blocks, technology objects and PLC data types anywhere in the PLC folder tree.</summary>
    internal static class PlcObjectFinder
    {
        private static readonly Regex AbsoluteNameRegex = new Regex(@"^(OB|FB|FC|DB)(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static PlcBlock FindBlock(PlcBlockGroup group, string name)
        {
            PlcBlock found = group.Blocks.Find(name);
            if (found != null) return found;
            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                found = FindBlock(sub, name);
                if (found != null) return found;
            }
            return null;
        }

        public static PlcType FindType(PlcTypeGroup group, string name)
        {
            PlcType found = group.Types.Find(name);
            if (found != null) return found;
            foreach (PlcTypeUserGroup sub in group.Groups)
            {
                found = FindType(sub, name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>
        /// Every existing object that a source could overwrite under this name: the block with that symbolic name,
        /// the technology object with that name and, for an absolute name such as "FC10", the block with that number.
        /// </summary>
        public static IEnumerable<PlcBlock> FindAffected(PlcSoftware plc, string name)
        {
            PlcBlock byName = FindBlock(plc.BlockGroup, name);
            if (byName != null) yield return byName;

            PlcBlock technologyObject = plc.TechnologicalObjectGroup?.TechnologicalObjects.Find(name);
            if (technologyObject != null) yield return technologyObject;

            Match absolute = AbsoluteNameRegex.Match(name);
            if (absolute.Success &&
                int.TryParse(absolute.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                PlcBlock byNumber = FindBlockByNumber(plc.BlockGroup, absolute.Groups[1].Value.ToUpperInvariant(), number);
                if (byNumber != null) yield return byNumber;
            }
        }

        private static PlcBlock FindBlockByNumber(PlcBlockGroup group, string kind, int number)
        {
            foreach (PlcBlock block in group.Blocks)
            {
                if (block.Number == number && KindOf(block) == kind) return block;
            }
            foreach (PlcBlockUserGroup sub in group.Groups)
            {
                PlcBlock found = FindBlockByNumber(sub, kind, number);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>The numbers that are taken in the PLC now, together with the numbers named in the plan.</summary>
        public static BlockNumberRegistry CollectNumbers(PlcSoftware plc, ResolvedPlcPlan plan)
        {
            BlockNumberRegistry numbers = BlockNumberRegistry.ForPlan(plan);
            AddNumbers(numbers, plc.BlockGroup);

            TechnologicalInstanceDBComposition technologyObjects = plc.TechnologicalObjectGroup?.TechnologicalObjects;
            if (technologyObjects != null)
            {
                foreach (TechnologicalInstanceDB technologyObject in technologyObjects)
                    numbers.Add("DB", technologyObject.Name, technologyObject.Number);
            }
            return numbers;
        }

        private static void AddNumbers(BlockNumberRegistry numbers, PlcBlockGroup group)
        {
            foreach (PlcBlock block in group.Blocks)
                numbers.Add(KindOf(block), block.Name, block.Number);
            foreach (PlcBlockUserGroup sub in group.Groups)
                AddNumbers(numbers, sub);
        }

        public static string KindOf(PlcBlock block)
        {
            if (block is OB) return "OB";
            if (block is FB) return "FB";
            if (block is FC) return "FC";
            return "DB";
        }
    }
}
