using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TiaGen.Core.Lad
{
    /// <summary>
    /// Compiles a validated LadBlockSpec into Siemens TIA Portal V17 SimaticML XML
    /// (SW/Interface/v5 + SW/NetworkSource/FlgNet/v4).
    /// Guarantees single-Powerrail wire consolidation and fan-out net wiring.
    /// </summary>
    public static class LadXmlGenerator
    {
        private static readonly XNamespace NsInterface = "http://www.siemens.com/automation/Openness/SW/Interface/v5";
        private static readonly XNamespace NsFlgNet = "http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4";

        private static readonly Regex TypedConstantRegex = new Regex(@"^[A-Za-z][A-Za-z0-9_]*#", RegexOptions.Compiled);
        private static readonly Regex IntLiteralRegex = new Regex(@"^-?\d+$", RegexOptions.Compiled);
        private static readonly Regex RealLiteralRegex = new Regex(@"^-?\d+\.\d+([eE][+-]?\d+)?$", RegexOptions.Compiled);

        private static readonly HashSet<string> StandardIecTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Bool", "Byte", "Word", "DWord", "LWord",
            "SInt", "USInt", "Int", "UInt", "DInt", "UDInt", "LInt", "ULInt",
            "Real", "LReal", "Time", "LTime", "S5Time", "Date", "Time_Of_Day", "DTL",
            "Char", "WChar", "String", "WString", "Void",
            "TON_TIME", "TOF_TIME", "TP_TIME", "TONR_TIME",
            "CTU_INT", "CTD_INT", "CTUD_INT", "CTU_DINT", "CTD_DINT", "CTUD_DINT"
        };

        private static readonly HashSet<string> VersionedSystemTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TON_TIME", "TOF_TIME", "TP_TIME", "TONR_TIME",
            "CTU_INT", "CTD_INT", "CTUD_INT", "CTU_DINT", "CTD_DINT", "CTUD_DINT"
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

            var attrList = new XElement("AttributeList");
            attrList.Add(new XElement("AutoNumber", spec.AutoNumber ? "true" : "false"));
            attrList.Add(new XElement("Interface", BuildInterfaceSections(spec, langs)));
            attrList.Add(new XElement("MemoryLayout", spec.OptimizedAccess ? "Optimized" : "Standard"));
            attrList.Add(new XElement("Name", spec.Name));
            int? effectiveNumber = (spec.Number.HasValue && spec.Number.Value > 0) ? spec.Number : (string.Equals(spec.BlockType, "OB", StringComparison.OrdinalIgnoreCase) ? (int?)(string.Equals(spec.SecondaryType, "Startup", StringComparison.OrdinalIgnoreCase) ? 100 : string.Equals(spec.SecondaryType, "CyclicInterrupt", StringComparison.OrdinalIgnoreCase) ? 30 : 1) : null);
            if (effectiveNumber.HasValue)
            {
                attrList.Add(new XElement("Number", effectiveNumber.Value.ToString(CultureInfo.InvariantCulture)));
            }
            attrList.Add(new XElement("ProgrammingLanguage", "LAD"));
            if (string.Equals(spec.BlockType, "OB", StringComparison.OrdinalIgnoreCase))
            {
                string secType = string.IsNullOrWhiteSpace(spec.SecondaryType) ? "ProgramCycle" : spec.SecondaryType;
                attrList.Add(new XElement("SecondaryType", secType));
            }

            var objList = new XElement("ObjectList");
            objList.Add(BuildMultilingualText("Comment", spec.Comment, langs, allocId));

            foreach (var net in spec.Networks ?? new List<LadNetworkSpec>())
            {
                var cuAttr = new XElement("AttributeList",
                    new XElement("NetworkSource", BuildFlgNet(net)),
                    new XElement("ProgrammingLanguage", "LAD"));

                var cuObj = new XElement("ObjectList",
                    BuildMultilingualText("Comment", net.Comment, langs, allocId),
                    BuildMultilingualText("Title", net.Title, langs, allocId));

                objList.Add(new XElement("SW.Blocks.CompileUnit",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "CompileUnits"),
                    cuAttr,
                    cuObj));
            }

            objList.Add(BuildMultilingualText("Title", spec.Title, langs, allocId));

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

            // Ensure UTF-8 declaration string (StringBuilder reports utf-16 in XmlWriter)
            return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"") + "\n";
        }

        private static string ResolveBlockXmlTag(string blockType)
        {
            if (string.Equals(blockType, "OB", StringComparison.OrdinalIgnoreCase)) return "SW.Blocks.OB";
            if (string.Equals(blockType, "FC", StringComparison.OrdinalIgnoreCase)) return "SW.Blocks.FC";
            return "SW.Blocks.FB";
        }

        private static XElement BuildInterfaceSections(LadBlockSpec spec, List<string> langs)
        {
            var sections = new XElement(NsInterface + "Sections");
            var iface = spec.Interface ?? new LadInterfaceSpec();

            if (string.Equals(spec.BlockType, "OB", StringComparison.OrdinalIgnoreCase))
            {
                var inputSec = new XElement(NsInterface + "Section", new XAttribute("Name", "Input"));
                if (string.Equals(spec.SecondaryType ?? "ProgramCycle", "ProgramCycle", StringComparison.OrdinalIgnoreCase))
                {
                    inputSec.Add(new XElement(NsInterface + "Member",
                        new XAttribute("Name", "Initial_Call"),
                        new XAttribute("Datatype", "Bool"),
                        new XAttribute("Accessibility", "Public"),
                        new XAttribute("Informative", "true"),
                        new XElement(NsInterface + "Comment",
                            new XElement(NsInterface + "MultiLanguageText",
                                new XAttribute("Lang", "en-US"),
                                "Initial call of this OB"))));
                    inputSec.Add(new XElement(NsInterface + "Member",
                        new XAttribute("Name", "Remanence"),
                        new XAttribute("Datatype", "Bool"),
                        new XAttribute("Accessibility", "Public"),
                        new XAttribute("Informative", "true"),
                        new XElement(NsInterface + "Comment",
                            new XElement(NsInterface + "MultiLanguageText",
                                new XAttribute("Lang", "en-US"),
                                "=True, if remanent data are available"))));
                }
                sections.Add(inputSec);
                sections.Add(BuildSection("Temp", iface.Temp));
                sections.Add(BuildSection("Constant", iface.Constant));
                return sections;
            }

            sections.Add(BuildSection("Input", iface.Input));
            sections.Add(BuildSection("Output", iface.Output));
            sections.Add(BuildSection("InOut", iface.InOut));

            if (string.Equals(spec.BlockType, "FB", StringComparison.OrdinalIgnoreCase))
            {
                sections.Add(BuildSection("Static", iface.Static));
            }

            sections.Add(BuildSection("Temp", iface.Temp));
            sections.Add(BuildSection("Constant", iface.Constant));

            if (string.Equals(spec.BlockType, "FC", StringComparison.OrdinalIgnoreCase))
            {
                string retType = string.IsNullOrWhiteSpace(spec.ReturnType) ? "Void" : NormalizeDatatype(spec.ReturnType);
                sections.Add(new XElement(NsInterface + "Section",
                    new XAttribute("Name", "Return"),
                    new XElement(NsInterface + "Member",
                        new XAttribute("Name", "Ret_Val"),
                        new XAttribute("Datatype", retType))));
            }

            return sections;
        }

        private static XElement BuildSection(string name, List<LadMemberSpec> members)
        {
            var sec = new XElement(NsInterface + "Section", new XAttribute("Name", name));
            foreach (var m in members ?? new List<LadMemberSpec>())
            {
                string dt = NormalizeDatatype(m.DataType);
                var el = new XElement(NsInterface + "Member",
                    new XAttribute("Name", m.Name),
                    new XAttribute("Datatype", dt));

                if (!string.IsNullOrWhiteSpace(m.Version))
                {
                    el.Add(new XAttribute("Version", m.Version));
                }
                else if (VersionedSystemTypes.Contains(m.DataType))
                {
                    el.Add(new XAttribute("Version", "1.0"));
                    el.Add(new XAttribute("Remanence", "NonRetain"));
                }

                if (!string.IsNullOrWhiteSpace(m.StartValue))
                {
                    el.Add(new XElement(NsInterface + "StartValue", m.StartValue));
                }

                if (m.Comment != null && m.Comment.Count > 0)
                {
                    var cmt = new XElement(NsInterface + "Comment");
                    foreach (var kv in m.Comment)
                    {
                        cmt.Add(new XElement(NsInterface + "MultiLanguageText",
                            new XAttribute("Lang", kv.Key),
                            kv.Value ?? string.Empty));
                    }
                    el.Add(cmt);
                }

                sec.Add(el);
            }
            return sec;
        }

        private static string NormalizeDatatype(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Bool";
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("\"") && trimmed.EndsWith("\"")) return trimmed;
            if (StandardIecTypes.Contains(trimmed)) return trimmed;
            if (trimmed.StartsWith("Array[", StringComparison.OrdinalIgnoreCase)) return trimmed;
            if (trimmed.StartsWith("String[", StringComparison.OrdinalIgnoreCase)) return trimmed;
            // Custom PLC Data Type (UDT) must be enclosed in double quotes in Interface/v5
            return $"\"{trimmed}\"";
        }

        private static XElement BuildMultilingualText(
            string compositionName,
            Dictionary<string, string> texts,
            List<string> defaultLangs,
            Func<string> allocId)
        {
            var items = new XElement("ObjectList");
            var effectiveLangs = new List<string>(defaultLangs);
            if (texts != null)
            {
                foreach (string k in texts.Keys)
                {
                    if (!effectiveLangs.Contains(k, StringComparer.OrdinalIgnoreCase))
                        effectiveLangs.Add(k);
                }
            }

            foreach (string lang in effectiveLangs)
            {
                string val = string.Empty;
                if (texts != null)
                {
                    foreach (var kv in texts)
                    {
                        if (string.Equals(kv.Key, lang, StringComparison.OrdinalIgnoreCase))
                        {
                            val = kv.Value ?? string.Empty;
                            break;
                        }
                    }
                }

                items.Add(new XElement("MultilingualTextItem",
                    new XAttribute("ID", allocId()),
                    new XAttribute("CompositionName", "Items"),
                    new XElement("AttributeList",
                        new XElement("Culture", lang),
                        new XElement("Text", val))));
            }

            return new XElement("MultilingualText",
                new XAttribute("ID", allocId()),
                new XAttribute("CompositionName", compositionName),
                items);
        }

        // -------------------------------------------------------------------
        // FlgNet/v4 Graph Builder
        // -------------------------------------------------------------------
        private static XElement BuildFlgNet(LadNetworkSpec network)
        {
            var builder = new FlgNetBuilder();
            builder.Build(network);
            return builder.ToXElement();
        }

        private readonly struct PinRef
        {
            public readonly bool IsPowerrail;
            public readonly int UId;
            public readonly string PinName;

            private PinRef(bool isPowerrail, int uid, string pinName)
            {
                IsPowerrail = isPowerrail;
                UId = uid;
                PinName = pinName;
            }

            public static PinRef Powerrail => new PinRef(true, 0, null);
            public static PinRef Pin(int uid, string pinName) => new PinRef(false, uid, pinName);
            public string Key => IsPowerrail ? "POWERRAIL" : $"{UId}:{PinName}";
        }

        private sealed class FlgNetBuilder
        {
            private int _nextUid = 21;
            private readonly List<XElement> _parts = new List<XElement>();
            private readonly List<string> _wireOrder = new List<string>();
            private readonly Dictionary<string, List<XElement>> _wiresBySourceKey = new Dictionary<string, List<XElement>>();
            private readonly List<XElement> _standaloneWires = new List<XElement>();

            private int AllocUid() => _nextUid++;

            public void Build(LadNetworkSpec net)
            {
                PinRef rungTail = net.Logic != null
                    ? EmitLogic(net.Logic, PinRef.Powerrail)
                    : PinRef.Powerrail;

                foreach (var output in net.Outputs ?? new List<LadOutputNode>())
                {
                    EmitOutput(output, rungTail);
                }
            }

            private PinRef EmitLogic(LadLogicNode node, PinRef entry)
            {
                string op = node.Op.ToLowerInvariant();
                switch (op)
                {
                    case "no":
                    case "nc":
                    {
                        int accUid = EmitAccess(node.Tag);
                        int partUid = AllocUid();
                        var part = new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", "Contact"),
                            new XAttribute("UId", partUid));
                        if (op == "nc")
                            part.Add(new XElement(NsFlgNet + "Negated", new XAttribute("Name", "operand")));
                        _parts.Add(part);

                        ConnectFlow(entry, partUid, "in");
                        ConnectIdentToPin(accUid, partUid, "operand");
                        return PinRef.Pin(partUid, "out");
                    }

                    case "and":
                    {
                        PinRef curr = entry;
                        foreach (var item in node.Items)
                            curr = EmitLogic(item, curr);
                        return curr;
                    }

                    case "or":
                    {
                        int orUid = AllocUid();
                        var branchExits = new List<PinRef>();
                        foreach (var item in node.Items)
                            branchExits.Add(EmitLogic(item, entry));

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", "O"),
                            new XAttribute("UId", orUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "Card"),
                                new XAttribute("Type", "Cardinality"),
                                branchExits.Count.ToString(CultureInfo.InvariantCulture))));

                        for (int i = 0; i < branchExits.Count; i++)
                        {
                            ConnectFlow(branchExits[i], orUid, "in" + (i + 1).ToString(CultureInfo.InvariantCulture));
                        }
                        return PinRef.Pin(orUid, "out");
                    }

                    case "p_trig":
                    case "n_trig":
                    {
                        int memUid = EmitAccess(node.Mem);
                        int partUid = AllocUid();
                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", op == "p_trig" ? "PBox" : "NBox"),
                            new XAttribute("UId", partUid)));

                        ConnectFlow(entry, partUid, "in");
                        ConnectIdentToPin(memUid, partUid, "bit");
                        return PinRef.Pin(partUid, "out");
                    }

                    case "cmp":
                    {
                        int leftUid = EmitAccess(node.Left, node.DataType);
                        int rightUid = EmitAccess(node.Right, node.DataType);
                        int partUid = AllocUid();
                        string srcType = string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType;

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", MapComparatorPartName(node.Cmp)),
                            new XAttribute("UId", partUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "SrcType"),
                                new XAttribute("Type", "Type"),
                                srcType)));

                        ConnectFlow(entry, partUid, "pre");
                        ConnectIdentToPin(leftUid, partUid, "in1");
                        ConnectIdentToPin(rightUid, partUid, "in2");
                        return PinRef.Pin(partUid, "out");
                    }

                    case "ton":
                    case "tof":
                    case "tp":
                    {
                        int timerUid = EmitTimerPart(op.ToUpperInvariant(), node.Instance, node.Pt, node.Et, entry);
                        return PinRef.Pin(timerUid, "Q");
                    }

                    default:
                        throw new NotSupportedException($"Unsupported LAD logic op: '{node.Op}'.");
                }
            }

            private void EmitOutput(LadOutputNode node, PinRef entry)
            {
                string op = node.Op.ToLowerInvariant();
                switch (op)
                {
                    case "coil":
                    case "ncoil":
                    case "set":
                    case "reset":
                    {
                        int accUid = EmitAccess(node.Tag);
                        int partUid = AllocUid();
                        string partName = op == "set" ? "SCoil" : op == "reset" ? "RCoil" : "Coil";
                        var part = new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", partName),
                            new XAttribute("UId", partUid));
                        if (op == "ncoil")
                            part.Add(new XElement(NsFlgNet + "Negated", new XAttribute("Name", "operand")));
                        _parts.Add(part);

                        ConnectFlow(entry, partUid, "in");
                        ConnectIdentToPin(accUid, partUid, "operand");
                        break;
                    }

                    case "move":
                    {
                        int fromUid = EmitAccess(node.From);
                        int toUid = EmitAccess(node.To);
                        int partUid = AllocUid();

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", "Move"),
                            new XAttribute("UId", partUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "Card"),
                                new XAttribute("Type", "Cardinality"),
                                "1")));

                        ConnectFlow(entry, partUid, "en");
                        ConnectIdentToPin(fromUid, partUid, "in");
                        ConnectPinToIdent(partUid, "out1", toUid);
                        break;
                    }

                    case "ton":
                    case "tof":
                    case "tp":
                    {
                        int timerUid = EmitTimerPart(op.ToUpperInvariant(), node.Instance, node.Pt, node.Et, entry);
                        if (!string.IsNullOrWhiteSpace(node.Q))
                        {
                            int qAccUid = EmitAccess(node.Q);
                            int coilUid = AllocUid();
                            _parts.Add(new XElement(NsFlgNet + "Part",
                                new XAttribute("Name", "Coil"),
                                new XAttribute("UId", coilUid)));

                            ConnectFlow(PinRef.Pin(timerUid, "Q"), coilUid, "in");
                            ConnectIdentToPin(qAccUid, coilUid, "operand");
                        }
                        break;
                    }

                    case "call":
                    {
                        EmitCall(node, entry);
                        break;
                    }

                    default:
                        throw new NotSupportedException($"Unsupported LAD output op: '{node.Op}'.");
                }
            }

            private int EmitTimerPart(string timerName, string instanceRef, string ptExpr, string etExpr, PinRef entry)
            {
                int ptUid = EmitAccess(ptExpr, "Time");
                int? etUid = !string.IsNullOrWhiteSpace(etExpr) ? (int?)EmitAccess(etExpr, "Time") : null;

                int partUid = AllocUid();
                int instUid = AllocUid();

                var part = new XElement(NsFlgNet + "Part",
                    new XAttribute("Name", timerName),
                    new XAttribute("Version", "1.0"),
                    new XAttribute("UId", partUid),
                    BuildInstanceElement(instanceRef, instUid),
                    new XElement(NsFlgNet + "TemplateValue",
                        new XAttribute("Name", "time_type"),
                        new XAttribute("Type", "Type"),
                        "Time"));
                _parts.Add(part);

                ConnectFlow(entry, partUid, "IN");
                ConnectIdentToPin(ptUid, partUid, "PT");
                if (etUid.HasValue)
                    ConnectPinToIdent(partUid, "ET", etUid.Value);
                else
                    ConnectPinToOpenCon(partUid, "ET");

                return partUid;
            }

            private void EmitCall(LadOutputNode node, PinRef entry)
            {
                string blockType = string.IsNullOrWhiteSpace(node.BlockType) ? "FB" : node.BlockType.ToUpperInvariant();
                var parameters = node.Parameters ?? new List<LadCallParamSpec>();

                // Allocate Access elements for connected parameters first
                var boundUids = new Dictionary<LadCallParamSpec, int>();
                foreach (var p in parameters)
                {
                    if (!string.IsNullOrWhiteSpace(p.Value))
                    {
                        boundUids[p] = EmitAccess(p.Value, p.DataType);
                    }
                }

                int callUid = AllocUid();
                var callInfo = new XElement(NsFlgNet + "CallInfo",
                    new XAttribute("Name", node.Block),
                    new XAttribute("BlockType", blockType));

                if (blockType == "FB")
                {
                    int instUid = AllocUid();
                    callInfo.Add(BuildInstanceElement(node.Instance, instUid));
                }

                foreach (var p in parameters)
                {
                    callInfo.Add(new XElement(NsFlgNet + "Parameter",
                        new XAttribute("Name", p.Name),
                        new XAttribute("Section", p.Section),
                        new XAttribute("Type", NormalizeDatatype(p.DataType))));
                }

                _parts.Add(new XElement(NsFlgNet + "Call",
                    new XAttribute("UId", callUid),
                    callInfo));

                ConnectFlow(entry, callUid, "en");

                foreach (var p in parameters)
                {
                    bool isOutput = string.Equals(p.Section, "Output", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(p.Section, "Return", StringComparison.OrdinalIgnoreCase);

                    if (boundUids.TryGetValue(p, out int valUid))
                    {
                        if (isOutput)
                            ConnectPinToIdent(callUid, p.Name, valUid);
                        else
                            ConnectIdentToPin(valUid, callUid, p.Name);
                    }
                    else
                    {
                        ConnectPinToOpenCon(callUid, p.Name);
                    }
                }
            }

            private XElement BuildInstanceElement(string instanceRef, int instUid)
            {
                string trimmed = (instanceRef ?? string.Empty).Trim();
                bool isLocal = trimmed.StartsWith("#");
                string clean = isLocal ? trimmed.Substring(1) : trimmed;

                var instEl = new XElement(NsFlgNet + "Instance",
                    new XAttribute("Scope", isLocal ? "LocalVariable" : "GlobalVariable"),
                    new XAttribute("UId", instUid));

                foreach (string comp in SplitSymbolComponents(clean))
                {
                    instEl.Add(new XElement(NsFlgNet + "Component", new XAttribute("Name", comp)));
                }
                return instEl;
            }

            private int EmitAccess(string expression, string expectedType = null)
            {
                int uid = AllocUid();
                string expr = (expression ?? string.Empty).Trim();

                // 1. Typed constant (T#3s, TIME#500ms, INT#10, WORD#16#0001)
                if (TypedConstantRegex.IsMatch(expr))
                {
                    _parts.Add(new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "TypedConstant"),
                        new XAttribute("UId", uid),
                        new XElement(NsFlgNet + "Constant",
                            new XElement(NsFlgNet + "ConstantValue", expr))));
                    return uid;
                }

                // 2. Boolean literal
                if (string.Equals(expr, "true", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(expr, "false", StringComparison.OrdinalIgnoreCase))
                {
                    _parts.Add(new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "LiteralConstant"),
                        new XAttribute("UId", uid),
                        new XElement(NsFlgNet + "Constant",
                            new XElement(NsFlgNet + "ConstantType", "Bool"),
                            new XElement(NsFlgNet + "ConstantValue", expr.ToUpperInvariant()))));
                    return uid;
                }

                // 3. Numeric literal (Int / DInt / Real)
                if (IntLiteralRegex.IsMatch(expr))
                {
                    string cType = !string.IsNullOrWhiteSpace(expectedType) && StandardIecTypes.Contains(expectedType)
                        ? expectedType
                        : "Int";
                    _parts.Add(new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "LiteralConstant"),
                        new XAttribute("UId", uid),
                        new XElement(NsFlgNet + "Constant",
                            new XElement(NsFlgNet + "ConstantType", cType),
                            new XElement(NsFlgNet + "ConstantValue", expr))));
                    return uid;
                }

                if (RealLiteralRegex.IsMatch(expr))
                {
                    string cType = string.Equals(expectedType, "LReal", StringComparison.OrdinalIgnoreCase) ? "LReal" : "Real";
                    _parts.Add(new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "LiteralConstant"),
                        new XAttribute("UId", uid),
                        new XElement(NsFlgNet + "Constant",
                            new XElement(NsFlgNet + "ConstantType", cType),
                            new XElement(NsFlgNet + "ConstantValue", expr))));
                    return uid;
                }

                // 4. LocalVariable (#name or #struct.field) vs GlobalVariable ("DB".Field or Tag)
                bool isLocal = expr.StartsWith("#");
                string symbolPath = isLocal ? expr.Substring(1) : expr;
                var symbolEl = new XElement(NsFlgNet + "Symbol");
                foreach (string comp in SplitSymbolComponents(symbolPath))
                {
                    symbolEl.Add(new XElement(NsFlgNet + "Component", new XAttribute("Name", comp)));
                }

                _parts.Add(new XElement(NsFlgNet + "Access",
                    new XAttribute("Scope", isLocal ? "LocalVariable" : "GlobalVariable"),
                    new XAttribute("UId", uid),
                    symbolEl));

                return uid;
            }

            private static IEnumerable<string> SplitSymbolComponents(string symbolPath)
            {
                var parts = new List<string>();
                var current = new StringBuilder();
                bool inQuotes = false;

                foreach (char c in symbolPath)
                {
                    if (c == '"')
                    {
                        inQuotes = !inQuotes;
                        continue;
                    }
                    if (c == '.' && !inQuotes)
                    {
                        if (current.Length > 0)
                        {
                            parts.Add(current.ToString());
                            current.Clear();
                        }
                        continue;
                    }
                    current.Append(c);
                }

                if (current.Length > 0)
                    parts.Add(current.ToString());

                return parts;
            }

            private void ConnectFlow(PinRef source, int targetUid, string targetPin)
            {
                string key = source.Key;
                if (!_wiresBySourceKey.TryGetValue(key, out List<XElement> nodes))
                {
                    nodes = new List<XElement>
                    {
                        source.IsPowerrail
                            ? new XElement(NsFlgNet + "Powerrail")
                            : new XElement(NsFlgNet + "NameCon",
                                new XAttribute("UId", source.UId),
                                new XAttribute("Name", source.PinName))
                    };
                    _wiresBySourceKey[key] = nodes;
                    _wireOrder.Add(key);
                }

                nodes.Add(new XElement(NsFlgNet + "NameCon",
                    new XAttribute("UId", targetUid),
                    new XAttribute("Name", targetPin)));
            }

            private void ConnectIdentToPin(int accessUid, int partUid, string pinName)
            {
                _standaloneWires.Add(new XElement(NsFlgNet + "Wire",
                    new XAttribute("UId", AllocUid()),
                    new XElement(NsFlgNet + "IdentCon", new XAttribute("UId", accessUid)),
                    new XElement(NsFlgNet + "NameCon",
                        new XAttribute("UId", partUid),
                        new XAttribute("Name", pinName))));
            }

            private void ConnectPinToIdent(int partUid, string pinName, int accessUid)
            {
                _standaloneWires.Add(new XElement(NsFlgNet + "Wire",
                    new XAttribute("UId", AllocUid()),
                    new XElement(NsFlgNet + "NameCon",
                        new XAttribute("UId", partUid),
                        new XAttribute("Name", pinName)),
                    new XElement(NsFlgNet + "IdentCon", new XAttribute("UId", accessUid))));
            }

            private void ConnectPinToOpenCon(int partUid, string pinName)
            {
                int wireUid = AllocUid();
                int openUid = AllocUid();
                _standaloneWires.Add(new XElement(NsFlgNet + "Wire",
                    new XAttribute("UId", wireUid),
                    new XElement(NsFlgNet + "NameCon",
                        new XAttribute("UId", partUid),
                        new XAttribute("Name", pinName)),
                    new XElement(NsFlgNet + "OpenCon", new XAttribute("UId", openUid))));
            }

            public XElement ToXElement()
            {
                var wiresEl = new XElement(NsFlgNet + "Wires");
                foreach (string key in _wireOrder)
                {
                    var w = new XElement(NsFlgNet + "Wire", new XAttribute("UId", AllocUid()));
                    foreach (var node in _wiresBySourceKey[key])
                        w.Add(node);
                    wiresEl.Add(w);
                }

                foreach (var w in _standaloneWires)
                {
                    wiresEl.Add(w);
                }

                return new XElement(NsFlgNet + "FlgNet",
                    new XElement(NsFlgNet + "Parts", _parts),
                    wiresEl);
            }

            private static string MapComparatorPartName(string cmp)
            {
                switch (cmp)
                {
                    case "==": return "Eq";
                    case "!=": return "Ne";
                    case ">": return "Gt";
                    case ">=": return "Ge";
                    case "<": return "Lt";
                    case "<=": return "Le";
                    default: throw new NotSupportedException($"Unsupported comparator: '{cmp}'.");
                }
            }
        }
    }
}
