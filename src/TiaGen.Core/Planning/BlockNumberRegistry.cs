using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using TiaGen.Core.IO;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Manifest;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Planning
{
    /// <summary>
    /// Block numbers in use in a PLC. An exported block carries its old number even when the numbering is
    /// automatic. TIA Portal keeps that number on import, also when another block has it already, and then
    /// aborts the compilation. Such a block gets a free number before the import.
    /// </summary>
    public sealed class BlockNumberRegistry
    {
        private const string DataBlock = "DB";

        private readonly Dictionary<string, Dictionary<string, int>> _used =
            new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, HashSet<int>> _reserved =
            new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A registry that keeps the numbers named in the plan for the blocks that ask for them.</summary>
        public static BlockNumberRegistry ForPlan(ResolvedPlcPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var registry = new BlockNumberRegistry();

            foreach (ResolvedSourceItem source in plan.ResolvedSources ?? new List<ResolvedSourceItem>())
            {
                if (SourceKinds.IsLad(source))
                    registry.ReserveLad(LadValidator.LoadFromFile(source.AbsolutePath));
                else if (SourceKinds.IsBlockImport(source.Kind))
                    registry.ReserveXml(source.AbsolutePath);
            }

            foreach (InstanceDbSpec db in plan.Options?.InstanceDbs ?? new List<InstanceDbSpec>())
            {
                if (!db.AutoNumber) registry.Reserve(DataBlock, db.Number);
            }

            foreach (ResolvedTechnologyObjectSpec item in plan.ResolvedTechnologyObjects ?? new List<ResolvedTechnologyObjectSpec>())
            {
                if (!string.IsNullOrWhiteSpace(item.ImportXmlAbsolute)) registry.ReserveXml(item.ImportXmlAbsolute);
                if (item.Spec?.AutoNumber == false && item.Spec.Number.HasValue) registry.Reserve(DataBlock, item.Spec.Number.Value);
            }
            return registry;
        }

        /// <summary>Records a block of the project; a block that is already known gets the new number.</summary>
        /// <param name="kind">OB, FB, FC or DB. Technology objects are data blocks.</param>
        public void Add(string kind, string name, int number)
        {
            if (!_used.TryGetValue(kind, out Dictionary<string, int> blocks))
                _used[kind] = blocks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            blocks[name] = number;
        }

        /// <summary>Keeps a number from being given to a renumbered block.</summary>
        public void Reserve(string kind, int number)
        {
            if (!_reserved.TryGetValue(kind, out HashSet<int> numbers))
                _reserved[kind] = numbers = new HashSet<int>();
            numbers.Add(number);
        }

        /// <returns>The file itself, or a copy with a free number when another block has the number.</returns>
        public string PrepareImport(string file, TempDirectory temp, List<DiagnosticIssue> warnings)
        {
            if (temp == null) throw new ArgumentNullException(nameof(temp));

            XDocument document = TryLoad(file);
            BlockHeader block = document == null ? null : ReadHeader(document);
            if (block == null || !block.AutoNumber || !_used.TryGetValue(block.Kind, out Dictionary<string, int> used))
                return file;

            string owner = OtherOwner(used, block.Name, block.Number);
            if (owner == null) return file;

            int number = FindFreeNumber(block, used);
            block.NumberElement.Value = number.ToString(CultureInfo.InvariantCulture);
            warnings.AddWarning(
                "BLOCK_RENUMBERED",
                TextFormat.Format(CoreText.Plc_BlockRenumbered, block.Name, block.Kind, number, block.Number, owner),
                file);

            return temp.WriteXml(
                "renumbered-" + block.Name,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + document.Root.ToString(SaveOptions.DisableFormatting));
        }

        private int FindFreeNumber(BlockHeader block, Dictionary<string, int> used)
        {
            // [INTENT AND RATIONALE] A block that is replaced keeps its number, so references by number stay valid.
            if (used.TryGetValue(block.Name, out int current) && OtherOwner(used, block.Name, current) == null)
                return current;

            var taken = new HashSet<int>(used.Values);
            if (_reserved.TryGetValue(block.Kind, out HashSet<int> reserved)) taken.UnionWith(reserved);

            int number = 1;
            while (taken.Contains(number)) number++;
            return number;
        }

        private static string OtherOwner(Dictionary<string, int> used, string name, int number)
        {
            return used
                .Where(b => b.Value == number && !string.Equals(b.Key, name, StringComparison.OrdinalIgnoreCase))
                .Select(b => b.Key)
                .FirstOrDefault();
        }

        private void ReserveLad(LadBlockSpec spec)
        {
            if (!spec.AutoNumber && spec.Number.HasValue && !string.IsNullOrWhiteSpace(spec.BlockType))
                Reserve(spec.BlockType, spec.Number.Value);
        }

        private void ReserveXml(string file)
        {
            XDocument document = TryLoad(file);
            BlockHeader block = document == null ? null : ReadHeader(document);
            if (block != null) Reserve(block.Kind, block.Number);
        }

        private static XDocument TryLoad(string file)
        {
            try
            {
                return SafeXml.LoadFile(file, LoadOptions.PreserveWhitespace);
            }
            catch (XmlException)
            {
                // [ERROR HANDLING AND EDGE CASES] The import of the original file reports the error with the position.
                return null;
            }
        }

        private static BlockHeader ReadHeader(XDocument document)
        {
            foreach (XElement element in document.Root.Elements())
            {
                string kind = KindOf(element.Name.LocalName);
                XElement attributes = element.Element("AttributeList");
                XElement number = attributes?.Element("Number");
                string name = attributes?.Element("Name")?.Value;
                if (kind == null || number == null || string.IsNullOrWhiteSpace(name) ||
                    !int.TryParse(number.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                    continue;

                // [ERROR HANDLING AND EDGE CASES] An export without default values omits AutoNumber when it is on.
                string autoNumber = attributes.Element("AutoNumber")?.Value;
                return new BlockHeader
                {
                    Kind = kind,
                    Name = name,
                    Number = value,
                    NumberElement = number,
                    AutoNumber = !string.Equals(autoNumber?.Trim(), "false", StringComparison.OrdinalIgnoreCase)
                };
            }
            return null;
        }

        // [INTENT AND RATIONALE] The number of an OB belongs to its event, so OBs are never renumbered.
        private static string KindOf(string elementName)
        {
            if (elementName == "SW.Blocks.FB") return "FB";
            if (elementName == "SW.Blocks.FC") return "FC";
            bool isDataBlock = elementName.EndsWith(DataBlock, StringComparison.Ordinal) &&
                (elementName.StartsWith("SW.Blocks.", StringComparison.Ordinal) ||
                 elementName.StartsWith("SW.TechnologicalObjects.", StringComparison.Ordinal));
            return isDataBlock ? DataBlock : null;
        }

        private sealed class BlockHeader
        {
            public string Kind { get; set; }
            public string Name { get; set; }
            public int Number { get; set; }
            public bool AutoNumber { get; set; }
            public XElement NumberElement { get; set; }
        }
    }
}
