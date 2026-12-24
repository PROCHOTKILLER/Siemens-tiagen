using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Reads the block or type interface sections and their (nested) members from SimaticML.
    /// </summary>
    internal static class InterfaceSummaryReader
    {
        internal static Dictionary<string, List<AiMemberSummary>> ParseInterface(XElement ifaceEl)
        {
            var result = new Dictionary<string, List<AiMemberSummary>>();
            if (ifaceEl == null) return result;

            XElement sections = ifaceEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Sections");
            if (sections == null) return result;

            foreach (XElement sec in sections.Elements().Where(e => e.Name.LocalName == "Section"))
            {
                string secName = sec.Attribute("Name")?.Value ?? "None";
                var members = ParseMembers(sec);
                if (members.Count > 0)
                    result[secName] = members;
            }

            return result;
        }

        private static List<AiMemberSummary> ParseMembers(XElement container)
        {
            var list = new List<AiMemberSummary>();
            foreach (XElement m in container.Elements().Where(e => e.Name.LocalName == "Member"))
            {
                var item = new AiMemberSummary
                {
                    Name = m.Attribute("Name")?.Value,
                    DataType = m.Attribute("Datatype")?.Value,
                    StartValue = m.Elements().FirstOrDefault(e => e.Name.LocalName == "StartValue")?.Value?.Trim()
                };

                XElement commentEl = m.Elements().FirstOrDefault(e => e.Name.LocalName == "Comment");
                if (commentEl != null)
                {
                    var cmt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (XElement txt in commentEl.Elements().Where(e => e.Name.LocalName == "MultiLanguageText"))
                    {
                        string lang = txt.Attribute("Lang")?.Value;
                        if (!string.IsNullOrEmpty(lang) && !string.IsNullOrWhiteSpace(txt.Value))
                            cmt[lang] = txt.Value.Trim();
                    }
                    if (cmt.Count > 0) item.Comment = cmt;
                }

                // Nested struct members (direct Member children or inside Sections/Section)
                var nested = new List<AiMemberSummary>();
                nested.AddRange(ParseMembers(m));
                foreach (XElement subSections in m.Elements().Where(e => e.Name.LocalName == "Sections"))
                {
                    foreach (XElement subSec in subSections.Elements().Where(e => e.Name.LocalName == "Section"))
                    {
                        nested.AddRange(ParseMembers(subSec));
                    }
                }
                if (nested.Count > 0) item.Members = nested;

                list.Add(item);
            }
            return list;
        }
    }
}
