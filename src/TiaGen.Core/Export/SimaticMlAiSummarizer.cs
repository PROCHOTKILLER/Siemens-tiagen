using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    public sealed class AiMemberSummary
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string StartValue { get; set; }
        public Dictionary<string, string> Comment { get; set; }
        public List<AiMemberSummary> Members { get; set; }
    }

    public sealed class AiNetworkSummary
    {
        public int Index { get; set; }
        public string Language { get; set; }
        public Dictionary<string, string> Title { get; set; }
        public Dictionary<string, string> Comment { get; set; }
        public List<string> Rungs { get; set; }
        public string SclCode { get; set; }
    }

    public sealed class AiBlockSummary
    {
        public string Kind { get; set; }
        public string Group { get; set; }
        public string Name { get; set; }
        public int? Number { get; set; }
        public string ProgrammingLanguage { get; set; }
        public string SecondaryType { get; set; }
        public string InstanceOfName { get; set; }
        public string MemoryLayout { get; set; }
        public Dictionary<string, string> Title { get; set; }
        public Dictionary<string, string> Comment { get; set; }
        public Dictionary<string, List<AiMemberSummary>> Interface { get; set; }
        public List<AiNetworkSummary> Networks { get; set; }
        public string SourceXmlRelativePath { get; set; }
    }

    /// <summary>
    /// Converts TIA Portal SimaticML XML (OB/FC/FB/GlobalDB/InstanceDB/UDT/TO)
    /// into a token-efficient, AI-readable JSON structure with reconstructed LAD rungs and SCL code.
    /// </summary>
    public static class SimaticMlAiSummarizer
    {
        private static readonly Dictionary<string, string> ComparatorSymbols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Eq"] = "==",
            ["Ne"] = "!=",
            ["Gt"] = ">",
            ["Ge"] = ">=",
            ["Lt"] = "<",
            ["Le"] = "<="
        };

        private static readonly HashSet<string> TimerParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TON", "TOF", "TP", "TONR"
        };

        private static readonly HashSet<string> CounterParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CTU", "CTD", "CTUD"
        };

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
            var ifaceDict = ParseInterface(ifaceEl);
            if (ifaceDict.Count > 0)
                summary.Interface = ifaceDict;

            if (objList != null)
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
                        Language = GetChildValue(cuAttr, "ProgrammingLanguage") ?? summary.ProgrammingLanguage,
                        Title = ExtractMultilingualText(cuObj, "Title"),
                        Comment = ExtractMultilingualText(cuObj, "Comment")
                    };

                    XElement flgNet = netSrc?.Elements().FirstOrDefault(e => e.Name.LocalName == "FlgNet");
                    XElement structuredText = netSrc?.Elements().FirstOrDefault(e => e.Name.LocalName == "StructuredText");

                    if (flgNet != null)
                    {
                        netSummary.Rungs = ReconstructFlgNetRungs(flgNet);
                    }
                    else if (structuredText != null)
                    {
                        netSummary.SclCode = ReconstructStructuredText(structuredText);
                    }

                    networks.Add(netSummary);
                }

                if (networks.Count > 0)
                    summary.Networks = networks;
            }

            return summary;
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

        private static Dictionary<string, List<AiMemberSummary>> ParseInterface(XElement ifaceEl)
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

        private static string ReconstructStructuredText(XElement stEl)
        {
            var sb = new StringBuilder();
            AppendStructuredTextChildren(stEl, sb);
            return sb.ToString().Trim();
        }

        private static void AppendStructuredTextChildren(XElement container, StringBuilder sb)
        {
            foreach (XElement node in container.Elements())
            {
                string tag = node.Name.LocalName;
                if (tag == "Token")
                {
                    sb.Append(node.Attribute("Text")?.Value);
                }
                else if (tag == "Blank")
                {
                    int count = 1;
                    if (int.TryParse(node.Attribute("Num")?.Value, out int n) && n > 0) count = n;
                    sb.Append(' ', count);
                }
                else if (tag == "NewLine")
                {
                    int count = 1;
                    if (int.TryParse(node.Attribute("Num")?.Value, out int n) && n > 0) count = n;
                    for (int i = 0; i < count; i++) sb.Append('\n');
                }
                else if (tag == "Access")
                {
                    string scope = node.Attribute("Scope")?.Value ?? string.Empty;
                    if (string.Equals(scope, "Call", StringComparison.OrdinalIgnoreCase))
                    {
                        AppendStructuredTextChildren(node, sb);
                    }
                    else
                    {
                        sb.Append(FormatAccessElement(node));
                    }
                }
                else if (tag == "Instruction")
                {
                    sb.Append(node.Attribute("Name")?.Value);
                    AppendStructuredTextChildren(node, sb);
                }
                else if (tag == "CallInfo")
                {
                    XElement inst = node.Elements().FirstOrDefault(e => e.Name.LocalName == "Instance");
                    if (inst != null)
                    {
                        sb.Append(FormatInstanceElement(inst));
                    }
                    else
                    {
                        sb.Append(node.Attribute("Name")?.Value);
                    }
                    AppendStructuredTextChildren(node, sb);
                }
                else if (tag == "Instance")
                {
                    // Handled by parent CallInfo
                }
                else if (tag == "Parameter")
                {
                    sb.Append(node.Attribute("Name")?.Value);
                    AppendStructuredTextChildren(node, sb);
                }
                else if (tag == "NamelessParameter")
                {
                    AppendStructuredTextChildren(node, sb);
                }
                else if (tag == "LineComment")
                {
                    string text = node.Elements().FirstOrDefault(e => e.Name.LocalName == "Text")?.Value ?? node.Value;
                    sb.Append("//").Append(text);
                }
                else if (tag == "Comment")
                {
                    string text = node.Elements().FirstOrDefault(e => e.Name.LocalName == "Text")?.Value ?? node.Value;
                    sb.Append("(*").Append(text).Append("*)");
                }
                else if (node.HasElements)
                {
                    AppendStructuredTextChildren(node, sb);
                }
            }
        }

        private static string FormatInstanceElement(XElement inst)
        {
            string scope = inst.Attribute("Scope")?.Value ?? string.Empty;
            var comps = inst.Elements()
                .Where(e => e.Name.LocalName == "Component")
                .Select(FormatComponentElement)
                .Where(n => !string.IsNullOrEmpty(n));
            string name = string.Join(".", comps);
            return string.Equals(scope, "LocalVariable", StringComparison.OrdinalIgnoreCase) ? "#" + name : name;
        }

        private static string FormatComponentElement(XElement comp)
        {
            string name = comp.Attribute("Name")?.Value ?? string.Empty;
            var sb = new StringBuilder(name);

            // Preserve array indexing inside <Component Name="Tablica_in"><Token Text="["/><Access .../><Token Text="]"/></Component>
            if (comp.HasElements)
            {
                bool hasBracketTokens = comp.Elements().Any(e => e.Name.LocalName == "Token");
                if (hasBracketTokens)
                {
                    AppendStructuredTextChildren(comp, sb);
                }
                else
                {
                    // FlgNet array access: <Component Name="Arr" AccessModifier="Array"><Access .../></Component>
                    var idxAccesses = comp.Elements()
                        .Where(e => e.Name.LocalName == "Access")
                        .Select(FormatAccessElement)
                        .ToList();
                    if (idxAccesses.Count > 0)
                        sb.Append('[').Append(string.Join(", ", idxAccesses)).Append(']');
                }
            }

            // Preserve bit/byte/word slice access (e.g. SliceAccessModifier="x0" -> .%X0)
            string slice = comp.Attribute("SliceAccessModifier")?.Value;
            if (!string.IsNullOrEmpty(slice) && !string.Equals(slice, "none", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(".%").Append(slice.ToUpperInvariant());
            }

            return sb.ToString();
        }

        private static string FormatAccessElement(XElement accessEl)
        {
            string scope = accessEl.Attribute("Scope")?.Value ?? string.Empty;

            if (string.Equals(scope, "Call", StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder();
                AppendStructuredTextChildren(accessEl, sb);
                if (sb.Length > 0) return sb.ToString();
            }

            XElement sym = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Symbol");
            if (sym != null)
            {
                var comps = sym.Elements()
                    .Where(e => e.Name.LocalName == "Component")
                    .Select(FormatComponentElement)
                    .Where(n => !string.IsNullOrEmpty(n))
                    .ToList();

                // Append trailing <Address BitOffset="..."/> slice when present without SliceAccessModifier
                string joined = string.Join(".", comps);
                XElement addr = sym.Elements().FirstOrDefault(e => e.Name.LocalName == "Address");
                if (addr != null)
                {
                    string area = addr.Attribute("Area")?.Value;
                    string type = addr.Attribute("Type")?.Value;
                    string bitOff = addr.Attribute("BitOffset")?.Value;
                    if (string.Equals(area, "None", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(type, "Bool", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrEmpty(bitOff) &&
                        joined.IndexOf(".%X", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        joined = $"{joined}.%X{bitOff}";
                    }
                }

                return string.Equals(scope, "LocalVariable", StringComparison.OrdinalIgnoreCase)
                    ? "#" + joined
                    : joined;
            }

            XElement cst = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Constant");
            if (cst != null)
            {
                string val = cst.Elements().FirstOrDefault(e => e.Name.LocalName == "ConstantValue")?.Value;
                if (!string.IsNullOrEmpty(val)) return val;

                // System / Hardware / User constants: <Constant Name="Suszarnia_10_VFD1~PROFINET_interface~Standard_telegram_1" />
                string cName = cst.Attribute("Name")?.Value;
                if (!string.IsNullOrEmpty(cName))
                    return string.Equals(scope, "LocalConstant", StringComparison.OrdinalIgnoreCase) ? "#" + cName : cName;
            }

            XElement call = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "CallInfo");
            if (call != null) return call.Attribute("Name")?.Value ?? "?";

            XElement instr = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Instruction");
            if (instr != null)
            {
                var sb = new StringBuilder(instr.Attribute("Name")?.Value ?? string.Empty);
                AppendStructuredTextChildren(instr, sb);
                return sb.ToString();
            }

            return "?";
        }

        // -------------------------------------------------------------------
        // FlgNet (LAD/FBD) Graph Reconstruction
        // -------------------------------------------------------------------
        private readonly struct WireEnd
        {
            public readonly string Kind; // POWERRAIL | IDENT | PIN | OPEN
            public readonly string UId;
            public readonly string Pin;

            public WireEnd(string kind, string uid = null, string pin = null)
            {
                Kind = kind;
                UId = uid;
                Pin = pin;
            }
        }

        private static List<string> ReconstructFlgNetRungs(XElement flgNet)
        {
            var rungs = new List<string>();
            XElement partsEl = flgNet.Elements().FirstOrDefault(e => e.Name.LocalName == "Parts");
            XElement wiresEl = flgNet.Elements().FirstOrDefault(e => e.Name.LocalName == "Wires");
            if (partsEl == null || wiresEl == null) return rungs;

            var accesses = new Dictionary<string, string>();
            var parts = new Dictionary<string, XElement>();
            var calls = new Dictionary<string, XElement>();
            var partOrder = new List<string>();
            var callOrder = new List<string>();

            foreach (XElement el in partsEl.Elements())
            {
                string tag = el.Name.LocalName;
                string uid = el.Attribute("UId")?.Value;
                if (string.IsNullOrEmpty(uid)) continue;

                if (tag == "Access")
                {
                    accesses[uid] = FormatAccessElement(el);
                }
                else if (tag == "Part")
                {
                    parts[uid] = el;
                    partOrder.Add(uid);
                }
                else if (tag == "Call")
                {
                    calls[uid] = el;
                    callOrder.Add(uid);
                }
            }

            var pinSource = new Dictionary<string, WireEnd>();
            var pinTargets = new Dictionary<string, List<WireEnd>>();
            var consumedParts = new HashSet<string>();
            var partInputPins = new Dictionary<string, List<string>>();
            var partOutputPins = new Dictionary<string, List<string>>();

            void RecordPin(Dictionary<string, List<string>> map, string uid, string pin)
            {
                if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(pin)) return;
                if (!map.TryGetValue(uid, out List<string> list))
                {
                    list = new List<string>();
                    map[uid] = list;
                }
                if (!list.Contains(pin, StringComparer.OrdinalIgnoreCase))
                    list.Add(pin);
            }

            foreach (XElement wire in wiresEl.Elements().Where(e => e.Name.LocalName == "Wire"))
            {
                var nodes = wire.Elements().ToList();
                if (nodes.Count < 2) continue;

                WireEnd src = ParseWireNode(nodes[0]);
                if (src.Kind == null) continue;

                if (src.Kind == "PIN")
                    RecordPin(partOutputPins, src.UId, src.Pin);

                for (int i = 1; i < nodes.Count; i++)
                {
                    WireEnd dst = ParseWireNode(nodes[i]);
                    if (dst.Kind == null) continue;

                    if (dst.Kind == "PIN")
                    {
                        RecordPin(partInputPins, dst.UId, dst.Pin);
                        pinSource[PinKey(dst.UId, dst.Pin)] = src;
                        if (src.Kind == "PIN")
                        {
                            // Do NOT mark ENO-chained action boxes (Move, Math, MB_SERVER, etc.) as consumed;
                            // they must still be emitted as standalone rungs even when their 'eno' feeds the next box!
                            if (!string.Equals(src.Pin, "eno", StringComparison.OrdinalIgnoreCase))
                                consumedParts.Add(src.UId);
                            AddTarget(pinTargets, PinKey(src.UId, src.Pin), dst);
                        }
                    }
                    else if (src.Kind == "PIN")
                    {
                        AddTarget(pinTargets, PinKey(src.UId, src.Pin), dst);
                    }
                }
            }

            string GetOperand(string uid, string pin)
            {
                string key = PinKey(uid, pin);
                if (pinSource.TryGetValue(key, out WireEnd s))
                {
                    if (s.Kind == "IDENT")
                        return accesses.TryGetValue(s.UId, out string v) ? v : "?";
                    if (s.Kind == "OPEN")
                        return "OPEN";
                    if (s.Kind == "PIN")
                    {
                        string srcName = parts.TryGetValue(s.UId, out XElement pEl)
                            ? (pEl.Attribute("Name")?.Value ?? $"UId{s.UId}")
                            : (calls.TryGetValue(s.UId, out XElement cEl)
                                ? (cEl.Elements().FirstOrDefault(e => e.Name.LocalName == "CallInfo")?.Attribute("Name")?.Value ?? $"Call{s.UId}")
                                : $"UId{s.UId}");
                        return $"{srcName}.{s.Pin}";
                    }
                }

                if (pinTargets.TryGetValue(key, out List<WireEnd> tgts))
                {
                    foreach (var t in tgts)
                    {
                        if (t.Kind == "IDENT") return accesses.TryGetValue(t.UId, out string v) ? v : "?";
                        if (t.Kind == "OPEN") return "OPEN";
                    }
                }
                return "?";
            }

            string FormatInstance(XElement parentEl)
            {
                XElement inst = parentEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Instance");
                if (inst == null) return "?";
                string scope = inst.Attribute("Scope")?.Value ?? string.Empty;
                var comps = inst.Elements()
                    .Where(e => e.Name.LocalName == "Component")
                    .Select(e => e.Attribute("Name")?.Value)
                    .Where(n => !string.IsNullOrEmpty(n));
                string name = string.Join(".", comps);
                return string.Equals(scope, "LocalVariable", StringComparison.OrdinalIgnoreCase) ? "#" + name : name;
            }

            string EvalFlow(WireEnd src, int depth)
            {
                if (depth > 48 || src.Kind == null || src.Kind == "POWERRAIL") return null;
                if (src.Kind != "PIN") return null;

                if (calls.TryGetValue(src.UId, out XElement callBox) &&
                    string.Equals(src.Pin, "eno", StringComparison.OrdinalIgnoreCase))
                {
                    pinSource.TryGetValue(PinKey(src.UId, "en"), out WireEnd callEn);
                    return EvalFlow(callEn, depth + 1);
                }

                if (!parts.TryGetValue(src.UId, out XElement el))
                    return $"UId{src.UId}.{src.Pin}";

                if (string.Equals(src.Pin, "eno", StringComparison.OrdinalIgnoreCase))
                {
                    pinSource.TryGetValue(PinKey(src.UId, "en"), out WireEnd boxEn);
                    return EvalFlow(boxEn, depth + 1);
                }

                string name = el.Attribute("Name")?.Value ?? string.Empty;
                var negated = new HashSet<string>(
                    el.Elements().Where(e => e.Name.LocalName == "Negated").Select(e => e.Attribute("Name")?.Value ?? string.Empty),
                    StringComparer.OrdinalIgnoreCase);

                if (string.Equals(name, "Contact", StringComparison.OrdinalIgnoreCase))
                {
                    string op = GetOperand(src.UId, "operand");
                    string term = negated.Contains("operand") ? $"NOT {op}" : op;
                    pinSource.TryGetValue(PinKey(src.UId, "in"), out WireEnd prevEnd);
                    string prev = EvalFlow(prevEnd, depth + 1);
                    return string.IsNullOrEmpty(prev) ? term : $"{prev} AND {term}";
                }

                if (string.Equals(name, "O", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "A", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "X", StringComparison.OrdinalIgnoreCase))
                {
                    int card = 2;
                    string cardStr = el.Elements()
                        .FirstOrDefault(e => e.Name.LocalName == "TemplateValue" && e.Attribute("Name")?.Value == "Card")?.Value;
                    if (int.TryParse(cardStr, out int parsedCard) && parsedCard > 0) card = parsedCard;

                    string joinOp = string.Equals(name, "O", StringComparison.OrdinalIgnoreCase) ? " OR "
                        : string.Equals(name, "X", StringComparison.OrdinalIgnoreCase) ? " XOR " : " AND ";

                    var branches = new List<string>();
                    for (int i = 1; i <= card; i++)
                    {
                        string inPin = "in" + i.ToString(CultureInfo.InvariantCulture);
                        if (pinSource.TryGetValue(PinKey(src.UId, inPin), out WireEnd bEnd))
                        {
                            string b = bEnd.Kind == "IDENT"
                                ? (accesses.TryGetValue(bEnd.UId, out string av) ? av : "?")
                                : EvalFlow(bEnd, depth + 1);
                            if (!string.IsNullOrEmpty(b))
                                branches.Add(negated.Contains(inPin) ? $"NOT {b}" : b);
                        }
                    }

                    if (branches.Count == 0) return null;
                    return branches.Count == 1 ? branches[0] : "(" + string.Join(joinOp, branches) + ")";
                }

                if (string.Equals(name, "Not", StringComparison.OrdinalIgnoreCase))
                {
                    pinSource.TryGetValue(PinKey(src.UId, "in"), out WireEnd prevEnd);
                    string prev = EvalFlow(prevEnd, depth + 1);
                    return string.IsNullOrEmpty(prev) ? "NOT(TRUE)" : $"NOT({prev})";
                }

                if (string.Equals(name, "PBox", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "NBox", StringComparison.OrdinalIgnoreCase))
                {
                    string bit = GetOperand(src.UId, "bit");
                    string trig = (string.Equals(name, "PBox", StringComparison.OrdinalIgnoreCase) ? "P_TRIG" : "N_TRIG") + $"({bit})";
                    pinSource.TryGetValue(PinKey(src.UId, "in"), out WireEnd prevEnd);
                    string prev = EvalFlow(prevEnd, depth + 1);
                    return string.IsNullOrEmpty(prev) ? trig : $"({prev} AND {trig})";
                }

                if (ComparatorSymbols.TryGetValue(name, out string sym))
                {
                    string left = GetOperand(src.UId, "in1");
                    string right = GetOperand(src.UId, "in2");
                    string cmp = $"({left} {sym} {right})";
                    pinSource.TryGetValue(PinKey(src.UId, "pre"), out WireEnd prevEnd);
                    string prev = EvalFlow(prevEnd, depth + 1);
                    return string.IsNullOrEmpty(prev) ? cmp : $"{prev} AND {cmp}";
                }

                if (string.Equals(name, "InRange", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "OutRange", StringComparison.OrdinalIgnoreCase))
                {
                    string min = GetOperand(src.UId, "min");
                    string val = GetOperand(src.UId, "in");
                    string max = GetOperand(src.UId, "max");
                    string rng = $"{name.ToUpperInvariant()}({min}..{max}, {val})";
                    pinSource.TryGetValue(PinKey(src.UId, "pre"), out WireEnd prevEnd);
                    string prev = EvalFlow(prevEnd, depth + 1);
                    return string.IsNullOrEmpty(prev) ? rng : $"{prev} AND {rng}";
                }

                if (string.Equals(name, "Sr", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "Rs", StringComparison.OrdinalIgnoreCase))
                {
                    string op = GetOperand(src.UId, "operand");
                    string sPin = string.Equals(name, "Sr", StringComparison.OrdinalIgnoreCase) ? "s" : "s1";
                    string rPin = string.Equals(name, "Sr", StringComparison.OrdinalIgnoreCase) ? "r1" : "r";
                    pinSource.TryGetValue(PinKey(src.UId, sPin), out WireEnd sEnd);
                    pinSource.TryGetValue(PinKey(src.UId, rPin), out WireEnd rEnd);
                    string sExpr = EvalFlow(sEnd, depth + 1) ?? "TRUE";
                    string rExpr = EvalFlow(rEnd, depth + 1) ?? "FALSE";
                    return $"{name.ToUpperInvariant()}({op}, S:={sExpr}, R:={rExpr}).{src.Pin}";
                }

                if (TimerParts.Contains(name))
                {
                    string inst = FormatInstance(el);
                    string pt = GetOperand(src.UId, "PT");
                    pinSource.TryGetValue(PinKey(src.UId, "IN"), out WireEnd prevEnd);
                    string prev = EvalFlow(prevEnd, depth + 1);
                    string tStr = $"{name.ToUpperInvariant()}({inst}, PT:={pt}).{src.Pin}";
                    return string.IsNullOrEmpty(prev) ? tStr : $"({prev} -> {tStr})";
                }

                if (CounterParts.Contains(name))
                {
                    string inst = FormatInstance(el);
                    string pv = GetOperand(src.UId, "PV");
                    string cv = GetOperand(src.UId, "CV");
                    string inPinName = string.Equals(name, "CTD", StringComparison.OrdinalIgnoreCase) ? "CD" : "CU";
                    pinSource.TryGetValue(PinKey(src.UId, inPinName), out WireEnd prevEnd);
                    string prev = EvalFlow(prevEnd, depth + 1);
                    string cStr = $"{name.ToUpperInvariant()}({inst}, PV:={pv}, CV=>{cv}).{src.Pin}";
                    return string.IsNullOrEmpty(prev) ? cStr : $"({prev} -> {cStr})";
                }

                return $"{name}({src.UId}).{src.Pin}";
            }

            // Emit terminal parts in deterministic order
            foreach (string uid in partOrder)
            {
                XElement el = parts[uid];
                string name = el.Attribute("Name")?.Value ?? string.Empty;
                var negated = new HashSet<string>(
                    el.Elements().Where(e => e.Name.LocalName == "Negated").Select(e => e.Attribute("Name")?.Value ?? string.Empty),
                    StringComparer.OrdinalIgnoreCase);

                if (string.Equals(name, "Coil", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "SCoil", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "RCoil", StringComparison.OrdinalIgnoreCase))
                {
                    pinSource.TryGetValue(PinKey(uid, "in"), out WireEnd inEnd);
                    string cond = EvalFlow(inEnd, 0);
                    string op = GetOperand(uid, "operand");
                    string act = string.Equals(name, "SCoil", StringComparison.OrdinalIgnoreCase) ? $"SET({op})"
                        : string.Equals(name, "RCoil", StringComparison.OrdinalIgnoreCase) ? $"RESET({op})"
                        : negated.Contains("operand") ? $"NCOIL({op})" : $"COIL({op})";
                    rungs.Add(string.IsNullOrEmpty(cond) ? act : $"IF ({cond}) -> {act}");
                }
                else if (string.Equals(name, "Move", StringComparison.OrdinalIgnoreCase))
                {
                    pinSource.TryGetValue(PinKey(uid, "en"), out WireEnd enEnd);
                    string cond = EvalFlow(enEnd, 0);
                    string from = GetOperand(uid, "in");
                    int card = 1;
                    string cardStr = el.Elements()
                        .FirstOrDefault(e => e.Name.LocalName == "TemplateValue" && e.Attribute("Name")?.Value == "Card")?.Value;
                    if (int.TryParse(cardStr, out int c) && c > 0) card = c;
                    var outs = Enumerable.Range(1, card).Select(i => GetOperand(uid, "out" + i)).ToList();
                    string act = $"MOVE({from} -> {string.Join(", ", outs)})";
                    rungs.Add(string.IsNullOrEmpty(cond) ? act : $"IF ({cond}) -> {act}");
                }
                else if (TimerParts.Contains(name) && !consumedParts.Contains(uid))
                {
                    pinSource.TryGetValue(PinKey(uid, "IN"), out WireEnd inEnd);
                    string cond = EvalFlow(inEnd, 0);
                    string inst = FormatInstance(el);
                    string pt = GetOperand(uid, "PT");
                    string et = GetOperand(uid, "ET");
                    string act = $"{name.ToUpperInvariant()}({inst}, PT:={pt}, ET=>{et})";
                    rungs.Add(string.IsNullOrEmpty(cond) ? act : $"IF ({cond}) -> {act}");
                }
                else if (CounterParts.Contains(name) && !consumedParts.Contains(uid))
                {
                    string inst = FormatInstance(el);
                    string pv = GetOperand(uid, "PV");
                    string cv = GetOperand(uid, "CV");
                    rungs.Add($"{name.ToUpperInvariant()}({inst}, PV:={pv}, CV=>{cv})");
                }
                else if (!consumedParts.Contains(uid) &&
                         !string.Equals(name, "Contact", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(name, "O", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(name, "A", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(name, "X", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(name, "Not", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(name, "PBox", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(name, "NBox", StringComparison.OrdinalIgnoreCase) &&
                         !ComparatorSymbols.ContainsKey(name) &&
                         !string.Equals(name, "InRange", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(name, "OutRange", StringComparison.OrdinalIgnoreCase))
                {
                    // Dynamic box formatter for any TIA instruction (MB_SERVER, NORM_X, SCALE_X, Add, Sub, SR, RS, Convert, etc.)
                    bool hasEn = pinSource.TryGetValue(PinKey(uid, "en"), out WireEnd enEnd);
                    string cond = hasEn ? EvalFlow(enEnd, 0) : null;

                    string inst = el.Elements().Any(e => e.Name.LocalName == "Instance") ? FormatInstance(el) : null;
                    string header = !string.IsNullOrEmpty(inst) ? $"{name}({inst})" : name;

                    var argsList = new List<string>();
                    if (partInputPins.TryGetValue(uid, out List<string> inPins))
                    {
                        foreach (string pin in inPins)
                        {
                            if (string.Equals(pin, "en", StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (pinSource.TryGetValue(PinKey(uid, pin), out WireEnd pSrc) &&
                                (pSrc.Kind == "POWERRAIL" || (pSrc.Kind == "PIN" && !string.Equals(pSrc.Pin, "eno", StringComparison.OrdinalIgnoreCase))))
                            {
                                string flowExpr = pSrc.Kind == "POWERRAIL" ? "TRUE" : (EvalFlow(pSrc, 0) ?? GetOperand(uid, pin));
                                argsList.Add($"{pin}:={flowExpr}");
                            }
                            else
                            {
                                string val = GetOperand(uid, pin);
                                if (negated.Contains(pin) && val != "OPEN")
                                    val = $"NOT {val}";
                                argsList.Add($"{pin}:={val}");
                            }
                        }
                    }

                    if (partOutputPins.TryGetValue(uid, out List<string> outPins))
                    {
                        foreach (string pin in outPins)
                        {
                            if (string.Equals(pin, "eno", StringComparison.OrdinalIgnoreCase))
                                continue;
                            argsList.Add($"{pin}=>{GetOperand(uid, pin)}");
                        }
                    }

                    string act = $"{header}({string.Join(", ", argsList)})";
                    rungs.Add(string.IsNullOrEmpty(cond) ? act : $"IF ({cond}) -> {act}");
                }
            }

            // Emit FB / FC Calls
            foreach (string uid in callOrder)
            {
                XElement el = calls[uid];
                pinSource.TryGetValue(PinKey(uid, "en"), out WireEnd enEnd);
                string cond = EvalFlow(enEnd, 0);

                XElement ci = el.Elements().FirstOrDefault(e => e.Name.LocalName == "CallInfo");
                if (ci == null) continue;

                string bName = ci.Attribute("Name")?.Value ?? "?";
                string bType = ci.Attribute("BlockType")?.Value ?? "FB";
                string header = string.Equals(bType, "FB", StringComparison.OrdinalIgnoreCase)
                    ? $"CALL {bName}({FormatInstance(ci)})"
                    : $"CALL {bName}";

                var pList = new List<string>();
                foreach (XElement p in ci.Elements().Where(e => e.Name.LocalName == "Parameter"))
                {
                    string pName = p.Attribute("Name")?.Value ?? "?";
                    string sec = p.Attribute("Section")?.Value ?? "Input";
                    string val = GetOperand(uid, pName);
                    string arrow = (string.Equals(sec, "Output", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(sec, "Return", StringComparison.OrdinalIgnoreCase)) ? "=>" : ":=";
                    pList.Add($"{pName}{arrow}{val}");
                }

                string callStr = $"{header}({string.Join(", ", pList)})";
                rungs.Add(string.IsNullOrEmpty(cond) ? callStr : $"IF ({cond}) -> {callStr}");
            }

            return rungs;
        }

        private static WireEnd ParseWireNode(XElement node)
        {
            string tag = node.Name.LocalName;
            if (tag == "Powerrail") return new WireEnd("POWERRAIL");
            if (tag == "IdentCon") return new WireEnd("IDENT", node.Attribute("UId")?.Value);
            if (tag == "NameCon") return new WireEnd("PIN", node.Attribute("UId")?.Value, node.Attribute("Name")?.Value);
            if (tag == "OpenCon") return new WireEnd("OPEN", node.Attribute("UId")?.Value);
            return default;
        }

        private static string PinKey(string uid, string pin) => $"{uid}:{pin}";

        private static void AddTarget(Dictionary<string, List<WireEnd>> map, string key, WireEnd target)
        {
            if (!map.TryGetValue(key, out List<WireEnd> list))
            {
                list = new List<WireEnd>();
                map[key] = list;
            }
            list.Add(target);
        }
    }
}
