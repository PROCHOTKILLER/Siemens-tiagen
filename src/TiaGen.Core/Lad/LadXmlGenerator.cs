using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace TiaGen.Core.Lad
{
    /// <summary>
    /// Compiles a validated LadBlockSpec into Siemens TIA Portal V17-V20 SimaticML XML
    /// (SW/Interface/v5 + SW/NetworkSource/FlgNet/v4).
    /// Supports contacts, coils, edges, comparators (including InRange/OutRange),
    /// timers (TON/TOF/TP/TONR), counters (CTU/CTD/CTUD), flip-flops (SR/RS),
    /// math (Add/Sub/Mul/Div/Mod/Max/Min/Limit), Convert, Normalize (NORM_X), ScaleX (SCALE_X),
    /// Move, indexed array access (DB.Arr[idx]), bit-slice access (Word.%X0),
    /// FB/FC/SystemFB calls, OB30 CyclicInterrupt / OB100 Startup, and EN/ENO chaining via 'then'.
    /// </summary>
    public static class LadXmlGenerator
    {
        /// <summary>
        /// OB types whose AutoNumber is read-only. TIA Portal V17 rejects the import of such an OB with a plain
        /// AutoNumber element ("Missing XML attribute 'ReadOnly' for attribute 'AutoNumber'").
        /// </summary>
        private static readonly HashSet<string> FixedNumberObTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "DiagnosticErrorInterrupt", "IOAccessError", "ProgrammingError", "PullOrPlugOfModules",
            "RackOrStationFailure", "Status", "TimeErrorInterrupt", "Update"
        };

        public static string GenerateXml(LadBlockSpec spec, int tiaMajorVersion = 17, IEnumerable<string> languages = null)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));

            var langs = (languages ?? new[] { "en-US", "pl-PL" })
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (langs.Count == 0) langs.Add("en-US");

            int nextId = 0;
            Func<string> allocId = () => (nextId++).ToString("X", CultureInfo.InvariantCulture);

            string blockTag = ResolveBlockXmlTag(spec.BlockType);
            string blockId = allocId(); // "0"

            bool isOb = string.Equals(spec.BlockType, "OB", StringComparison.OrdinalIgnoreCase);
            string secType = string.IsNullOrWhiteSpace(spec.SecondaryType) ? "ProgramCycle" : spec.SecondaryType;

            var attrList = new XElement("AttributeList");
            if (!isOb || !FixedNumberObTypes.Contains(secType))
            {
                attrList.Add(new XElement("AutoNumber", spec.AutoNumber ? "true" : "false"));
            }

            // [INTENT AND RATIONALE] CyclicTime and PhaseOffset are left out on purpose, see CyclicInterruptTiming.
            attrList.Add(new XElement("Interface", LadInterfaceWriter.BuildInterfaceSections(spec, langs)));
            attrList.Add(new XElement("MemoryLayout", spec.OptimizedAccess ? "Optimized" : "Standard"));
            attrList.Add(new XElement("Name", spec.Name));
            if (!spec.AutoNumber && spec.Number.HasValue && spec.Number.Value > 0)
            {
                attrList.Add(new XElement("Number", spec.Number.Value.ToString(CultureInfo.InvariantCulture)));
            }
            attrList.Add(new XElement("ProgrammingLanguage", "LAD"));
            if (isOb)
            {
                attrList.Add(new XElement("SecondaryType", secType));
            }

            var objList = new XElement("ObjectList");
            objList.Add(LadMultilingualText.Build("Comment", spec.Comment, langs, allocId));

            foreach (var net in spec.Networks ?? new List<LadNetworkSpec>())
            {
                var cuAttr = new XElement("AttributeList",
                    new XElement("NetworkSource", FlgNetBuilder.BuildFlgNet(net)),
                    new XElement("ProgrammingLanguage", "LAD"));

                var cuObj = new XElement("ObjectList",
                    LadMultilingualText.Build("Comment", net.Comment, langs, allocId),
                    LadMultilingualText.Build("Title", net.Title, langs, allocId));

                objList.Add(new XElement("SW.Blocks.CompileUnit",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "CompileUnits"),
                    cuAttr,
                    cuObj));
            }

            objList.Add(LadMultilingualText.Build("Title", spec.Title, langs, allocId));

            var blockEl = new XElement(blockTag,
                new XAttribute("ID", blockId),
                attrList,
                objList);

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("Document",
                    new XElement("Engineering", new XAttribute("version", $"V{tiaMajorVersion}")),
                    blockEl));

            var sb = new StringBuilder();
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true,
                IndentChars = "  ",
                NewLineChars = "\n",
                OmitXmlDeclaration = false
            };
            using (var writer = XmlWriter.Create(sb, settings))
            {
                doc.Save(writer);
            }

            return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"") + "\n";
        }

        private static string ResolveBlockXmlTag(string blockType)
        {
            if (string.Equals(blockType, "OB", StringComparison.OrdinalIgnoreCase)) return "SW.Blocks.OB";
            if (string.Equals(blockType, "FC", StringComparison.OrdinalIgnoreCase)) return "SW.Blocks.FC";
            return "SW.Blocks.FB";
        }
    }
}
