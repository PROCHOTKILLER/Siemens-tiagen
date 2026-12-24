using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Converts TIA Portal SimaticML XML (OB/FC/FB/GlobalDB/InstanceDB/UDT/TO)
    /// into a token-efficient, AI-readable JSON structure with reconstructed LAD rungs and SCL code.
    /// </summary>
    public static class SimaticMlAiSummarizer
    {
        public static AiBlockSummary SummarizeXml(string xmlContent, string groupPath = "", string relativeXmlPath = null)
        {
            if (string.IsNullOrWhiteSpace(xmlContent))
                throw new ArgumentException("XML content is empty.", nameof(xmlContent));

            XDocument doc = XDocument.Parse(xmlContent);
            XElement root = doc.Root;
            if (root == null)
                throw new InvalidOperationException("SimaticML XML has no root element.");

            XElement entity = root.Elements().FirstOrDefault(e =>
                e.Name.LocalName.StartsWith("SW.", StringComparison.OrdinalIgnoreCase));

            if (entity == null)
                throw new InvalidOperationException("No SW.* block or type element found in SimaticML XML.");

            string kind = MapEntityKind(entity.Name.LocalName);
            XElement attrList = entity.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
            XElement objList = entity.Elements().FirstOrDefault(e => e.Name.LocalName == "ObjectList");

            var summary = new AiBlockSummary
            {
                Kind = kind,
                Group = groupPath ?? string.Empty,
                Name = GetChildValue(attrList, "Name"),
                ProgrammingLanguage = GetChildValue(attrList, "ProgrammingLanguage"),
                SecondaryType = GetChildValue(attrList, "SecondaryType"),
                InstanceOfName = GetChildValue(attrList, "InstanceOfName"),
                MemoryLayout = GetChildValue(attrList, "MemoryLayout"),
                Title = ExtractMultilingualText(objList, "Title"),
                Comment = ExtractMultilingualText(objList, "Comment"),
                SourceXmlRelativePath = relativeXmlPath
            };

            string numStr = GetChildValue(attrList, "Number");
            if (int.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num))
                summary.Number = num;

            XElement ifaceEl = attrList?.Elements().FirstOrDefault(e => e.Name.LocalName == "Interface");
            var ifaceDict = InterfaceSummaryReader.ParseInterface(ifaceEl);
            if (ifaceDict.Count > 0)
                summary.Interface = ifaceDict;

            if (objList != null)
            {
                var networks = ReadNetworks(objList, summary.ProgrammingLanguage);
                if (networks.Count > 0)
                    summary.Networks = networks;
            }

            return summary;
        }

        private static List<AiNetworkSummary> ReadNetworks(XElement objList, string blockLanguage)
        {
            var networks = new List<AiNetworkSummary>();
            int netIndex = 1;
            foreach (XElement cu in objList.Elements().Where(e => e.Name.LocalName == "SW.Blocks.CompileUnit"))
            {
                XElement cuAttr = cu.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
                XElement cuObj = cu.Elements().FirstOrDefault(e => e.Name.LocalName == "ObjectList");
                XElement netSrc = cuAttr?.Elements().FirstOrDefault(e => e.Name.LocalName == "NetworkSource");

                var netSummary = new AiNetworkSummary
                {
                    Index = netIndex++,
                    Language = GetChildValue(cuAttr, "ProgrammingLanguage") ?? blockLanguage,
                    Title = ExtractMultilingualText(cuObj, "Title"),
                    Comment = ExtractMultilingualText(cuObj, "Comment")
                };

                XElement flgNet = netSrc?.Elements().FirstOrDefault(e => e.Name.LocalName == "FlgNet");
                XElement structuredText = netSrc?.Elements().FirstOrDefault(e => e.Name.LocalName == "StructuredText");

                if (flgNet != null)
                {
                    netSummary.Rungs = FlgNetRungReader.ReconstructFlgNetRungs(flgNet);
                }
                else if (structuredText != null)
                {
                    netSummary.SclCode = StructuredTextReconstructor.ReconstructStructuredText(structuredText);
                }

                networks.Add(netSummary);
            }

            return networks;
        }

        private static string MapEntityKind(string localName)
        {
            if (localName.EndsWith(".OB", StringComparison.OrdinalIgnoreCase)) return "OB";
            if (localName.EndsWith(".FC", StringComparison.OrdinalIgnoreCase)) return "FC";
            if (localName.EndsWith(".FB", StringComparison.OrdinalIgnoreCase)) return "FB";
            if (localName.EndsWith(".GlobalDB", StringComparison.OrdinalIgnoreCase)) return "GlobalDB";
            if (localName.EndsWith(".InstanceDB", StringComparison.OrdinalIgnoreCase)) return "InstanceDB";
            if (localName.EndsWith(".PlcStruct", StringComparison.OrdinalIgnoreCase)) return "UDT";
            if (localName.IndexOf("Technological", StringComparison.OrdinalIgnoreCase) >= 0) return "TechnologyObject";
            return localName;
        }

        private static string GetChildValue(XElement parent, string localName)
        {
            string val = parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value;
            return string.IsNullOrWhiteSpace(val) ? null : val.Trim();
        }

        private static Dictionary<string, string> ExtractMultilingualText(XElement objList, string compositionName)
        {
            if (objList == null) return null;
            XElement mt = objList.Elements().FirstOrDefault(e =>
                e.Name.LocalName == "MultilingualText" &&
                string.Equals(e.Attribute("CompositionName")?.Value, compositionName, StringComparison.OrdinalIgnoreCase));
            if (mt == null) return null;

            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (XElement item in mt.Descendants().Where(e => e.Name.LocalName == "MultilingualTextItem"))
            {
                XElement al = item.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
                string culture = GetChildValue(al, "Culture");
                string text = GetChildValue(al, "Text");
                if (!string.IsNullOrEmpty(culture) && !string.IsNullOrEmpty(text))
                    dict[culture] = text;
            }

            return dict.Count > 0 ? dict : null;
        }
    }
}
