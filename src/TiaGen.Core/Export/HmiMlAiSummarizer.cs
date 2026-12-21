using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    public sealed class AiHmiTagSummary
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string Connection { get; set; }
        public string PlcTag { get; set; }
        public string Address { get; set; }
        public string AcquisitionCycle { get; set; }
        public string AcquisitionMode { get; set; }
        public Dictionary<string, string> Comment { get; set; }
    }

    public sealed class AiHmiTagTableSummary
    {
        public string Name { get; set; }
        public string Folder { get; set; }
        public List<AiHmiTagSummary> Tags { get; set; } = new List<AiHmiTagSummary>();
        public string SourceXmlRelativePath { get; set; }
    }

    public sealed class AiHmiConnectionSummary
    {
        public string Name { get; set; }
        public string Driver { get; set; }
        public string Partner { get; set; }
        public Dictionary<string, string> Parameters { get; set; }
        public string SourceXmlRelativePath { get; set; }
    }

    public sealed class AiHmiScreenEventSummary
    {
        public string SourceObject { get; set; }
        public string EventName { get; set; }
        public string Action { get; set; }
        public Dictionary<string, string> Parameters { get; set; }
    }

    public sealed class AiHmiScreenSummary
    {
        public string Kind { get; set; } // Screen | Template | Popup | Slidein | Overview
        public string Folder { get; set; }
        public string Name { get; set; }
        public int? Number { get; set; }
        public List<string> ReferencedTags { get; set; } = new List<string>();
        public List<string> VisibleTexts { get; set; } = new List<string>();
        public List<AiHmiScreenEventSummary> Events { get; set; } = new List<AiHmiScreenEventSummary>();
        public string SourceXmlRelativePath { get; set; }
    }

    public sealed class AiHmiScriptSummary
    {
        public string Folder { get; set; }
        public string Name { get; set; }
        public string FunctionType { get; set; }
        public List<string> Parameters { get; set; }
        public string Code { get; set; }
        public string SourceXmlRelativePath { get; set; }
    }

    public sealed class AiHmiTextListEntrySummary
    {
        public string From { get; set; }
        public string To { get; set; }
        public Dictionary<string, string> Text { get; set; }
    }

    public sealed class AiHmiTextListSummary
    {
        public string Name { get; set; }
        public string Selection { get; set; }
        public List<AiHmiTextListEntrySummary> Entries { get; set; } = new List<AiHmiTextListEntrySummary>();
        public string SourceXmlRelativePath { get; set; }
    }

    /// <summary>
    /// Parses TIA Portal Openness HMI XML exports (WinCC Comfort / Advanced HmiTarget)
    /// into compact, token-efficient JSON summaries for AI reasoning.
    /// </summary>
    public static class HmiMlAiSummarizer
    {
        public static AiHmiTagTableSummary SummarizeTagTableXml(string xmlContent, string folder = "", string relXmlPath = null)
        {
            XDocument doc = XDocument.Parse(xmlContent);
            XElement tableEl = doc.Descendants().FirstOrDefault(e =>
                e.Name.LocalName.EndsWith(".TagTable", StringComparison.OrdinalIgnoreCase));

            var summary = new AiHmiTagTableSummary
            {
                Name = GetAttrValue(tableEl, "Name") ?? "TagTable",
                Folder = folder ?? string.Empty,
                SourceXmlRelativePath = relXmlPath
            };

            foreach (XElement tagEl in doc.Descendants().Where(e =>
                e.Name.LocalName.EndsWith(".Tag", StringComparison.OrdinalIgnoreCase) &&
                !e.Name.LocalName.EndsWith(".TagTable", StringComparison.OrdinalIgnoreCase)))
            {
                var item = new AiHmiTagSummary
                {
                    Name = GetAttrValue(tagEl, "Name"),
                    DataType = GetLinkTargetName(tagEl, "HmiDataType") ?? GetAttrValue(tagEl, "HmiDataType") ?? GetAttrValue(tagEl, "DataType"),
                    Connection = GetLinkTargetName(tagEl, "Connection"),
                    PlcTag = GetLinkTargetName(tagEl, "ControllerTag") ?? GetAttrValue(tagEl, "SymbolicAccessName"),
                    Address = GetAttrValue(tagEl, "Address") ?? GetAttrValue(tagEl, "LogicalAddress"),
                    AcquisitionCycle = GetLinkTargetName(tagEl, "AcquisitionCycle"),
                    AcquisitionMode = GetAttrValue(tagEl, "AcquisitionMode"),
                    Comment = ExtractMultilingualText(tagEl, "Comment")
                };

                if (!string.IsNullOrEmpty(item.Name))
                    summary.Tags.Add(item);
            }

            return summary;
        }

        public static AiHmiConnectionSummary SummarizeConnectionXml(string xmlContent, string relXmlPath = null)
        {
            XDocument doc = XDocument.Parse(xmlContent);
            XElement connEl = doc.Descendants().FirstOrDefault(e =>
                e.Name.LocalName.EndsWith(".Connection", StringComparison.OrdinalIgnoreCase));

            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (connEl != null)
            {
                XElement attrList = connEl.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
                if (attrList != null)
                {
                    foreach (XElement el in attrList.Elements())
                    {
                        string k = el.Name.LocalName;
                        if (string.Equals(k, "Name", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(k, "CommunicationDriver", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string v = el.Value?.Trim();
                        if (!string.IsNullOrEmpty(v))
                            parameters[k] = v;
                    }
                }
            }

            return new AiHmiConnectionSummary
            {
                Name = GetAttrValue(connEl, "Name") ?? "Connection",
                Driver = GetAttrValue(connEl, "CommunicationDriver"),
                Partner = GetLinkTargetName(connEl, "Partner") ?? GetAttrValue(connEl, "Partner") ?? GetAttrValue(connEl, "Station"),
                Parameters = parameters.Count > 0 ? parameters : null,
                SourceXmlRelativePath = relXmlPath
            };
        }

        public static AiHmiScreenSummary SummarizeScreenXml(string xmlContent, string kind = "Screen", string folder = "", string relXmlPath = null)
        {
            XDocument doc = XDocument.Parse(xmlContent);
            XElement screenEl = doc.Root?.Elements().FirstOrDefault(e =>
                e.Name.LocalName.StartsWith("Hmi.Screen.", StringComparison.OrdinalIgnoreCase));

            var summary = new AiHmiScreenSummary
            {
                Kind = kind,
                Folder = folder ?? string.Empty,
                Name = GetAttrValue(screenEl, "Name") ?? GetAttrValue(screenEl, "SlideinType") ?? kind,
                SourceXmlRelativePath = relXmlPath
            };

            string numStr = GetAttrValue(screenEl, "Number");
            if (int.TryParse(numStr, out int num))
                summary.Number = num;

            var tagSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var textSet = new HashSet<string>(StringComparer.Ordinal);
            var events = new List<AiHmiScreenEventSummary>();

            // 1. Collect all linked HMI tags across screen items, IO fields, animations, dynamizations
            foreach (XElement linkList in doc.Descendants().Where(e => e.Name.LocalName == "LinkList"))
            {
                foreach (XElement link in linkList.Elements())
                {
                    string targetType = link.Attribute("TargetID")?.Value ?? string.Empty;
                    string linkName = link.Name.LocalName;
                    bool isTagLink = linkName.IndexOf("Tag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     linkName.Equals("ProcessValue", StringComparison.OrdinalIgnoreCase) ||
                                     linkName.Equals("Variable", StringComparison.OrdinalIgnoreCase);
                    if (!isTagLink) continue;

                    string name = link.Elements().FirstOrDefault(e => e.Name.LocalName == "Name")?.Value?.Trim();
                    if (!string.IsNullOrEmpty(name))
                        tagSet.Add(name);
                }
            }

            // 2. Collect human-readable labels/captions (strip HTML tags if WinCC emits <body...>)
            foreach (XElement mtItem in doc.Descendants().Where(e => e.Name.LocalName == "MultilingualTextItem"))
            {
                XElement al = mtItem.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
                string rawText = al?.Elements().FirstOrDefault(e => e.Name.LocalName == "Text")?.Value;
                string cleaned = CleanWinCcText(rawText);
                if (!string.IsNullOrEmpty(cleaned) && cleaned.Length <= 160)
                    textSet.Add(cleaned);
            }

            // 3. Collect screen events / button actions (ActivateScreen, SetBit, InvertBit, VBScript calls, etc.)
            foreach (XElement fnEntry in doc.Descendants().Where(e =>
                e.Name.LocalName.EndsWith(".FunctionListEntry", StringComparison.OrdinalIgnoreCase)))
            {
                string actionName = GetAttrValue(fnEntry, "Name");
                if (string.IsNullOrEmpty(actionName)) continue;

                // Walk ancestors to find event name and owning screen item name
                string eventName = fnEntry.Ancestors()
                    .FirstOrDefault(a => a.Name.LocalName.EndsWith(".Event", StringComparison.OrdinalIgnoreCase))
                    ?.Attribute("CompositionName")?.Value;
                if (string.IsNullOrEmpty(eventName))
                {
                    XElement evEl = fnEntry.Ancestors()
                        .FirstOrDefault(a => a.Name.LocalName.EndsWith(".Event", StringComparison.OrdinalIgnoreCase));
                    eventName = GetAttrValue(evEl, "Name");
                }

                string ownerName = fnEntry.Ancestors()
                    .Where(a => a.Name.LocalName.StartsWith("Hmi.Screen.", StringComparison.OrdinalIgnoreCase))
                    .Select(a => GetAttrValue(a, "Name"))
                    .FirstOrDefault(n => !string.IsNullOrEmpty(n));

                var fnParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (XElement pEl in fnEntry.Descendants().Where(e =>
                    e.Name.LocalName.EndsWith(".FunctionListEntryParameter", StringComparison.OrdinalIgnoreCase)))
                {
                    string pName = GetAttrValue(pEl, "Name");
                    string pVal = GetAttrValue(pEl, "Value")
                        ?? GetLinkTargetName(pEl, "Value")
                        ?? pEl.Descendants().FirstOrDefault(d => d.Name.LocalName == "Name" && d.Parent?.Parent?.Name.LocalName == "LinkList")?.Value?.Trim();

                    if (!string.IsNullOrEmpty(pName) && !string.IsNullOrEmpty(pVal))
                    {
                        fnParams[pName] = pVal;
                        if (pName.IndexOf("Tag", StringComparison.OrdinalIgnoreCase) >= 0)
                            tagSet.Add(pVal);
                    }
                }

                events.Add(new AiHmiScreenEventSummary
                {
                    SourceObject = ownerName,
                    EventName = eventName,
                    Action = actionName,
                    Parameters = fnParams.Count > 0 ? fnParams : null
                });
            }

            summary.ReferencedTags = tagSet.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
            summary.VisibleTexts = textSet.Take(80).ToList();
            summary.Events = events;
            return summary;
        }

        public static AiHmiScriptSummary SummarizeVbScriptXml(string xmlContent, string folder = "", string relXmlPath = null)
        {
            XDocument doc = XDocument.Parse(xmlContent);
            XElement scriptEl = doc.Descendants().FirstOrDefault(e =>
                e.Name.LocalName.EndsWith(".VBScript", StringComparison.OrdinalIgnoreCase));

            var paramNames = doc.Descendants()
                .Where(e => e.Name.LocalName.EndsWith("Parameter", StringComparison.OrdinalIgnoreCase))
                .Select(e => GetAttrValue(e, "Name"))
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();

            return new AiHmiScriptSummary
            {
                Folder = folder ?? string.Empty,
                Name = GetAttrValue(scriptEl, "Name") ?? "VBScript",
                FunctionType = GetAttrValue(scriptEl, "FunctionType"),
                Parameters = paramNames.Count > 0 ? paramNames : null,
                Code = GetAttrValue(scriptEl, "Code"),
                SourceXmlRelativePath = relXmlPath
            };
        }

        public static AiHmiTextListSummary SummarizeTextListXml(string xmlContent, string relXmlPath = null)
        {
            XDocument doc = XDocument.Parse(xmlContent);
            XElement listEl = doc.Descendants().FirstOrDefault(e =>
                e.Name.LocalName.EndsWith(".TextList", StringComparison.OrdinalIgnoreCase));

            var summary = new AiHmiTextListSummary
            {
                Name = GetAttrValue(listEl, "Name") ?? "TextList",
                Selection = GetAttrValue(listEl, "Selection"),
                SourceXmlRelativePath = relXmlPath
            };

            foreach (XElement entryEl in doc.Descendants().Where(e =>
                e.Name.LocalName.EndsWith(".TextListEntry", StringComparison.OrdinalIgnoreCase)))
            {
                summary.Entries.Add(new AiHmiTextListEntrySummary
                {
                    From = GetAttrValue(entryEl, "From") ?? GetAttrValue(entryEl, "DefaultEntry"),
                    To = GetAttrValue(entryEl, "To"),
                    Text = ExtractMultilingualText(entryEl, "Text")
                });
            }

            return summary;
        }

        private static string GetAttrValue(XElement entity, string attrName)
        {
            if (entity == null) return null;
            XElement attrList = entity.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
            string val = attrList?.Elements().FirstOrDefault(e => e.Name.LocalName == attrName)?.Value;
            return string.IsNullOrWhiteSpace(val) ? null : val.Trim();
        }

        private static string GetLinkTargetName(XElement entity, string linkElementName)
        {
            if (entity == null) return null;
            XElement linkList = entity.Elements().FirstOrDefault(e => e.Name.LocalName == "LinkList");
            XElement link = linkList?.Elements().FirstOrDefault(e =>
                string.Equals(e.Name.LocalName, linkElementName, StringComparison.OrdinalIgnoreCase));
            string name = link?.Elements().FirstOrDefault(e => e.Name.LocalName == "Name")?.Value;
            return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        }

        private static Dictionary<string, string> ExtractMultilingualText(XElement entity, string compositionName)
        {
            if (entity == null) return null;
            XElement objList = entity.Elements().FirstOrDefault(e => e.Name.LocalName == "ObjectList");
            if (objList == null) return null;

            XElement mt = objList.Elements().FirstOrDefault(e =>
                e.Name.LocalName == "MultilingualText" &&
                string.Equals(e.Attribute("CompositionName")?.Value, compositionName, StringComparison.OrdinalIgnoreCase));
            if (mt == null) return null;

            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (XElement item in mt.Descendants().Where(e => e.Name.LocalName == "MultilingualTextItem"))
            {
                XElement al = item.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
                string culture = al?.Elements().FirstOrDefault(e => e.Name.LocalName == "Culture")?.Value?.Trim();
                string raw = al?.Elements().FirstOrDefault(e => e.Name.LocalName == "Text")?.Value;
                string cleaned = CleanWinCcText(raw);
                if (!string.IsNullOrEmpty(culture) && !string.IsNullOrEmpty(cleaned))
                    dict[culture] = cleaned;
            }
            return dict.Count > 0 ? dict : null;
        }

        private static string CleanWinCcText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim();
            // Strip WinCC HTML wrapper (<body><p>Text</p></body>) when present
            if (s.StartsWith("<", StringComparison.Ordinal) && s.Contains(">"))
            {
                try
                {
                    XElement parsed = XElement.Parse("<root>" + s + "</root>");
                    s = parsed.Value;
                }
                catch
                {
                    // Fallback simple tag strip
                    var sb = new System.Text.StringBuilder(s.Length);
                    bool inTag = false;
                    foreach (char ch in s)
                    {
                        if (ch == '<') inTag = true;
                        else if (ch == '>') inTag = false;
                        else if (!inTag) sb.Append(ch);
                    }
                    s = sb.ToString();
                }
            }
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }
    }
}
