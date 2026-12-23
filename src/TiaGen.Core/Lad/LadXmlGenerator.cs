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
        private static readonly XNamespace NsInterface = "http://www.siemens.com/automation/Openness/SW/Interface/v5";
        private static readonly XNamespace NsFlgNet = "http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4";

        private static readonly Regex TypedConstantRegex = new Regex(@"^[A-Za-z][A-Za-z0-9_]*#", RegexOptions.Compiled);
        private static readonly Regex IntLiteralRegex = new Regex(@"^-?\d+$", RegexOptions.Compiled);
        private static readonly Regex RealLiteralRegex = new Regex(@"^-?\d+\.\d+([eE][+-]?\d+)?$", RegexOptions.Compiled);
        private static readonly Regex SliceModifierRegex = new Regex(@"^%([XBWD])(\d+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly HashSet<string> StandardIecTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Bool", "Byte", "Word", "DWord", "LWord",
            "SInt", "USInt", "Int", "UInt", "DInt", "UDInt", "LInt", "ULInt",
            "Real", "LReal", "Time", "LTime", "S5Time", "Date", "Time_Of_Day", "DTL",
            "Char", "WChar", "String", "WString", "Void",
            "TON_TIME", "TOF_TIME", "TP_TIME", "TONR_TIME",
            "CTU_SINT", "CTD_SINT", "CTUD_SINT",
            "CTU_USINT", "CTD_USINT", "CTUD_USINT",
            "CTU_INT", "CTD_INT", "CTUD_INT",
            "CTU_UINT", "CTD_UINT", "CTUD_UINT",
            "CTU_DINT", "CTD_DINT", "CTUD_DINT",
            "CTU_UDINT", "CTD_UDINT", "CTUD_UDINT"
        };

        private static readonly HashSet<string> VersionedSystemTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TON_TIME", "TOF_TIME", "TP_TIME", "TONR_TIME",
            "CTU_SINT", "CTD_SINT", "CTUD_SINT",
            "CTU_USINT", "CTD_USINT", "CTUD_USINT",
            "CTU_INT", "CTD_INT", "CTUD_INT",
            "CTU_UINT", "CTD_UINT", "CTUD_UINT",
            "CTU_DINT", "CTD_DINT", "CTUD_DINT",
            "CTU_UDINT", "CTD_UDINT", "CTUD_UDINT"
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

            bool isOb = string.Equals(spec.BlockType, "OB", StringComparison.OrdinalIgnoreCase);
            string secType = string.IsNullOrWhiteSpace(spec.SecondaryType) ? "ProgramCycle" : spec.SecondaryType;

            if (isOb && string.Equals(secType, "CyclicInterrupt", StringComparison.OrdinalIgnoreCase))
            {
                if (spec.CyclicTimeUs.HasValue && spec.CyclicTimeUs.Value > 0)
                    attrList.Add(new XElement("CyclicTime", spec.CyclicTimeUs.Value.ToString(CultureInfo.InvariantCulture)));
                // TIA Portal omits PhaseOffset from its own exports when it is zero.
                if (spec.PhaseOffsetUs.HasValue && spec.PhaseOffsetUs.Value > 0)
                    attrList.Add(new XElement("PhaseOffset", spec.PhaseOffsetUs.Value.ToString(CultureInfo.InvariantCulture)));
            }

            attrList.Add(new XElement("Interface", BuildInterfaceSections(spec, langs)));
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
                string secType = spec.SecondaryType ?? "ProgramCycle";
                var inputSec = new XElement(NsInterface + "Section", new XAttribute("Name", "Input"));
                if (string.Equals(secType, "ProgramCycle", StringComparison.OrdinalIgnoreCase))
                {
                    inputSec.Add(BuildInformativeMember("Initial_Call", "Bool", "Initial call of this OB"));
                    inputSec.Add(BuildInformativeMember("Remanence", "Bool", "=True, if remanent data are available"));
                }
                else if (string.Equals(secType, "CyclicInterrupt", StringComparison.OrdinalIgnoreCase))
                {
                    inputSec.Add(BuildInformativeMember("Initial_Call", "Bool", "Initial call of this OB"));
                    inputSec.Add(BuildInformativeMember("Event_Count", "Int", "Events discarded"));
                }
                else if (string.Equals(secType, "Startup", StringComparison.OrdinalIgnoreCase))
                {
                    inputSec.Add(BuildInformativeMember("LostRetentive", "Bool", "True if retentive data are lost"));
                    inputSec.Add(BuildInformativeMember("LostRTC", "Bool", "True if date and time are lost"));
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

        private static XElement BuildInformativeMember(string name, string dataType, string commentEn)
        {
            return new XElement(NsInterface + "Member",
                new XAttribute("Name", name),
                new XAttribute("Datatype", dataType),
                new XAttribute("Accessibility", "Public"),
                new XAttribute("Informative", "true"),
                new XElement(NsInterface + "Comment",
                    new XElement(NsInterface + "MultiLanguageText",
                        new XAttribute("Lang", "en-US"),
                        commentEn)));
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

                    case "not":
                    {
                        PinRef curr = entry;
                        if (node.Items != null && node.Items.Count > 0)
                        {
                            foreach (var item in node.Items)
                                curr = EmitLogic(item, curr);
                        }
                        int partUid = AllocUid();
                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", "Not"),
                            new XAttribute("UId", partUid)));
                        ConnectFlow(curr, partUid, "in");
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
                        string srcType = string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType;
                        int leftUid = EmitAccess(node.Left, srcType);
                        int rightUid = EmitAccess(node.Right, srcType);
                        int partUid = AllocUid();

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

                    case "in_range":
                    case "out_range":
                    {
                        string srcType = string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType;
                        int minUid = EmitAccess(node.Min, srcType);
                        int valUid = EmitAccess(node.Value, srcType);
                        int maxUid = EmitAccess(node.Max, srcType);
                        int partUid = AllocUid();

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", op == "in_range" ? "InRange" : "OutRange"),
                            new XAttribute("UId", partUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "SrcType"),
                                new XAttribute("Type", "Type"),
                                srcType)));

                        ConnectFlow(entry, partUid, "pre");
                        ConnectIdentToPin(minUid, partUid, "min");
                        ConnectIdentToPin(valUid, partUid, "in");
                        ConnectIdentToPin(maxUid, partUid, "max");
                        return PinRef.Pin(partUid, "out");
                    }

                    case "ton":
                    case "tof":
                    case "tp":
                    case "tonr":
                    {
                        int timerUid = EmitTimerPart(op.ToUpperInvariant(), node.Instance, node.Pt, node.Et, node.Reset, entry);
                        return PinRef.Pin(timerUid, "Q");
                    }

                    case "ctu":
                    case "ctd":
                    case "ctud":
                    {
                        int cntUid = EmitCounterPart(
                            op.ToUpperInvariant(),
                            node.Instance,
                            node.DataType,
                            node.Pv,
                            node.Cv,
                            node.Reset,
                            node.Load,
                            node.Cd,
                            entry);
                        return PinRef.Pin(cntUid, op == "ctud" ? "QU" : "Q");
                    }

                    case "sr":
                    case "rs":
                    {
                        int ffUid = EmitFlipFlopPart(op == "sr", node.Tag, node.Set, node.SetLogic, node.Reset, node.ResetLogic, entry);
                        return PinRef.Pin(ffUid, "q");
                    }

                    default:
                        throw new NotSupportedException($"Unsupported LAD logic op: '{node.Op}'.");
                }
            }

            private void EmitOutput(LadOutputNode node, PinRef entry)
            {
                string op = node.Op.ToLowerInvariant();
                PinRef? chainExit = null;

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
                        chainExit = PinRef.Pin(partUid, "out");
                        break;
                    }

                    case "sr":
                    case "rs":
                    {
                        int ffUid = EmitFlipFlopPart(op == "sr", node.Tag, node.Set, node.SetLogic, node.Reset, node.ResetLogic, entry);
                        PinRef qPin = PinRef.Pin(ffUid, "q");
                        if (!string.IsNullOrWhiteSpace(node.Q))
                        {
                            EmitCoilFromPin(qPin, node.Q);
                        }
                        chainExit = qPin;
                        break;
                    }

                    case "move":
                    {
                        int fromUid = EmitAccess(node.From, node.DataType);
                        int toUid = EmitAccess(node.To, node.DataType);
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
                        chainExit = PinRef.Pin(partUid, "eno");
                        break;
                    }

                    case "ton":
                    case "tof":
                    case "tp":
                    case "tonr":
                    {
                        int timerUid = EmitTimerPart(op.ToUpperInvariant(), node.Instance, node.Pt, node.Et, node.Reset, entry);
                        PinRef qPin = PinRef.Pin(timerUid, "Q");
                        if (!string.IsNullOrWhiteSpace(node.Q))
                        {
                            EmitCoilFromPin(qPin, node.Q);
                        }
                        chainExit = qPin;
                        break;
                    }

                    case "ctu":
                    case "ctd":
                    case "ctud":
                    {
                        int cntUid = EmitCounterPart(
                            op.ToUpperInvariant(),
                            node.Instance,
                            node.DataType,
                            node.Pv,
                            node.Cv,
                            node.Reset,
                            node.Load,
                            node.Cd,
                            entry);
                        PinRef qPin = PinRef.Pin(cntUid, op == "ctud" ? "QU" : "Q");
                        if (!string.IsNullOrWhiteSpace(node.Q))
                        {
                            EmitCoilFromPin(qPin, node.Q);
                        }
                        if (op == "ctud" && !string.IsNullOrWhiteSpace(node.Qd))
                        {
                            EmitCoilFromPin(PinRef.Pin(cntUid, "QD"), node.Qd);
                        }
                        chainExit = qPin;
                        break;
                    }

                    case "add":
                    case "mul":
                    {
                        string srcType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Int") : node.DataType;
                        var operands = (node.Inputs != null && node.Inputs.Count >= 2)
                            ? node.Inputs
                            : new List<string> { node.In1, node.In2 };

                        var inUids = operands.Select(expr => EmitAccess(expr, srcType)).ToList();
                        int outUid = EmitAccess(node.Out ?? node.To, srcType);
                        int partUid = AllocUid();

                        string partName = op == "add" ? "Add" : "Mul";

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", partName),
                            new XAttribute("UId", partUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "Card"),
                                new XAttribute("Type", "Cardinality"),
                                inUids.Count.ToString(CultureInfo.InvariantCulture)),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "SrcType"),
                                new XAttribute("Type", "Type"),
                                srcType)));

                        ConnectFlow(entry, partUid, "en");
                        for (int i = 0; i < inUids.Count; i++)
                        {
                            ConnectIdentToPin(inUids[i], partUid, "in" + (i + 1).ToString(CultureInfo.InvariantCulture));
                        }
                        ConnectPinToIdent(partUid, "out", outUid);
                        chainExit = PinRef.Pin(partUid, "eno");
                        break;
                    }

                    // MIN, MAX and LIMIT are versioned library instructions. Unlike the built-in
                    // Add/Mul they use upper-case names and pins, lower-case template names and
                    // DisabledENO="true". TIA Portal rejects the built-in form for them
                    // ("ENO cannot be deactivated for the 'Max' instruction").
                    case "max":
                    case "min":
                    {
                        string valueType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Int") : node.DataType;
                        var operands = (node.Inputs != null && node.Inputs.Count >= 2)
                            ? node.Inputs
                            : new List<string> { node.In1, node.In2 };

                        var inUids = operands.Select(expr => EmitAccess(expr, valueType)).ToList();
                        int outUid = EmitAccess(node.Out ?? node.To, valueType);
                        int partUid = AllocUid();

                        _parts.Add(BuildLibraryInstruction(op == "max" ? "MAX" : "MIN", partUid, valueType, inUids.Count));

                        ConnectFlow(entry, partUid, "en");
                        for (int i = 0; i < inUids.Count; i++)
                        {
                            ConnectIdentToPin(inUids[i], partUid, "IN" + (i + 1).ToString(CultureInfo.InvariantCulture));
                        }
                        ConnectPinToIdent(partUid, "OUT", outUid);
                        chainExit = PinRef.Pin(partUid, "eno");
                        break;
                    }

                    case "sub":
                    case "div":
                    case "mod":
                    {
                        string srcType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Int") : node.DataType;
                        int in1Uid = EmitAccess(node.In1, srcType);
                        int in2Uid = EmitAccess(node.In2, srcType);
                        int outUid = EmitAccess(node.Out ?? node.To, srcType);
                        int partUid = AllocUid();
                        string partName = op == "sub" ? "Sub" : op == "div" ? "Div" : "Mod";

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", partName),
                            new XAttribute("UId", partUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "SrcType"),
                                new XAttribute("Type", "Type"),
                                srcType)));

                        ConnectFlow(entry, partUid, "en");
                        ConnectIdentToPin(in1Uid, partUid, "in1");
                        ConnectIdentToPin(in2Uid, partUid, "in2");
                        ConnectPinToIdent(partUid, "out", outUid);
                        chainExit = PinRef.Pin(partUid, "eno");
                        break;
                    }

                    case "limit":
                    {
                        string valueType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Real") : node.DataType;
                        int minUid = EmitAccess(node.Min, valueType);
                        int valUid = EmitAccess(node.Value, valueType);
                        int maxUid = EmitAccess(node.Max, valueType);
                        int outUid = EmitAccess(node.Out ?? node.To, valueType);
                        int partUid = AllocUid();

                        _parts.Add(BuildLibraryInstruction("LIMIT", partUid, valueType, null));

                        ConnectFlow(entry, partUid, "en");
                        ConnectIdentToPin(minUid, partUid, "MN");
                        ConnectIdentToPin(valUid, partUid, "IN");
                        ConnectIdentToPin(maxUid, partUid, "MX");
                        ConnectPinToIdent(partUid, "OUT", outUid);
                        chainExit = PinRef.Pin(partUid, "eno");
                        break;
                    }

                    case "convert":
                    {
                        string srcType = node.SrcType;
                        string destType = node.DestType;
                        int inUid = EmitAccess(node.From ?? node.In1 ?? node.Value, srcType);
                        int outUid = EmitAccess(node.Out ?? node.To, destType);
                        int partUid = AllocUid();

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", "Convert"),
                            new XAttribute("UId", partUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "SrcType"),
                                new XAttribute("Type", "Type"),
                                srcType),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "DestType"),
                                new XAttribute("Type", "Type"),
                                destType)));

                        ConnectFlow(entry, partUid, "en");
                        ConnectIdentToPin(inUid, partUid, "in");
                        ConnectPinToIdent(partUid, "out", outUid);
                        chainExit = PinRef.Pin(partUid, "eno");
                        break;
                    }

                    case "norm_x":
                    case "scale_x":
                    {
                        bool isNorm = op == "norm_x";
                        string srcType = string.IsNullOrWhiteSpace(node.SrcType) ? (isNorm ? "Int" : "Real") : node.SrcType;
                        string destType = string.IsNullOrWhiteSpace(node.DestType) ? "Real" : node.DestType;
                        string rangeType = isNorm ? srcType : destType;

                        int minUid = EmitAccess(node.Min, rangeType);
                        int valUid = EmitAccess(node.Value, srcType);
                        int maxUid = EmitAccess(node.Max, rangeType);
                        int outUid = EmitAccess(node.Out ?? node.To, destType);
                        int partUid = AllocUid();

                        _parts.Add(new XElement(NsFlgNet + "Part",
                            new XAttribute("Name", isNorm ? "Normalize" : "Scale_X"),
                            new XAttribute("UId", partUid),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "SrcType"),
                                new XAttribute("Type", "Type"),
                                srcType),
                            new XElement(NsFlgNet + "TemplateValue",
                                new XAttribute("Name", "DestType"),
                                new XAttribute("Type", "Type"),
                                destType)));

                        ConnectFlow(entry, partUid, "en");
                        ConnectIdentToPin(minUid, partUid, "min");
                        ConnectIdentToPin(valUid, partUid, "value");
                        ConnectIdentToPin(maxUid, partUid, "max");
                        ConnectPinToIdent(partUid, "out", outUid);
                        chainExit = PinRef.Pin(partUid, "eno");
                        break;
                    }

                    case "call":
                    {
                        int callUid = EmitCall(node, entry);
                        chainExit = PinRef.Pin(callUid, "eno");
                        break;
                    }

                    default:
                        throw new NotSupportedException($"Unsupported LAD output op: '{node.Op}'.");
                }

                if (chainExit.HasValue && node.Then != null && node.Then.Count > 0)
                {
                    foreach (var next in node.Then)
                    {
                        EmitOutput(next, chainExit.Value);
                    }
                }
            }

            private static XElement BuildLibraryInstruction(string name, int partUid, string valueType, int? cardinality)
            {
                var part = new XElement(NsFlgNet + "Part",
                    new XAttribute("Name", name),
                    new XAttribute("Version", "1.0"),
                    new XAttribute("UId", partUid),
                    new XAttribute("DisabledENO", "true"));

                if (cardinality.HasValue)
                {
                    part.Add(new XElement(NsFlgNet + "TemplateValue",
                        new XAttribute("Name", "card"),
                        new XAttribute("Type", "Cardinality"),
                        cardinality.Value.ToString(CultureInfo.InvariantCulture)));
                }

                part.Add(new XElement(NsFlgNet + "TemplateValue",
                    new XAttribute("Name", "value_type"),
                    new XAttribute("Type", "Type"),
                    valueType));
                return part;
            }

            private void EmitCoilFromPin(PinRef sourcePin, string coilTag)
            {
                int qAccUid = EmitAccess(coilTag);
                int coilUid = AllocUid();
                _parts.Add(new XElement(NsFlgNet + "Part",
                    new XAttribute("Name", "Coil"),
                    new XAttribute("UId", coilUid)));

                ConnectFlow(sourcePin, coilUid, "in");
                ConnectIdentToPin(qAccUid, coilUid, "operand");
            }

            private int EmitTimerPart(
                string timerName,
                string instanceRef,
                string ptExpr,
                string etExpr,
                string resetExpr,
                PinRef entry)
            {
                int ptUid = EmitAccess(ptExpr, "Time");
                int? etUid = !string.IsNullOrWhiteSpace(etExpr) ? (int?)EmitAccess(etExpr, "Time") : null;
                int? rUid = (timerName == "TONR" && !string.IsNullOrWhiteSpace(resetExpr))
                    ? (int?)EmitAccess(resetExpr, "Bool")
                    : null;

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
                if (timerName == "TONR")
                {
                    if (rUid.HasValue)
                        ConnectIdentToPin(rUid.Value, partUid, "R");
                    else
                        ConnectOpenConToPin(partUid, "R");
                }
                ConnectIdentToPin(ptUid, partUid, "PT");
                if (etUid.HasValue)
                    ConnectPinToIdent(partUid, "ET", etUid.Value);
                else
                    ConnectPinToOpenCon(partUid, "ET");

                return partUid;
            }

            private int EmitCounterPart(
                string counterName,
                string instanceRef,
                string valueType,
                string pvExpr,
                string cvExpr,
                string resetExpr,
                string loadExpr,
                string cdExpr,
                PinRef entry)
            {
                string valType = string.IsNullOrWhiteSpace(valueType) ? "Int" : valueType;
                int pvUid = EmitAccess(pvExpr, valType);
                int? cvUid = !string.IsNullOrWhiteSpace(cvExpr) ? (int?)EmitAccess(cvExpr, valType) : null;
                int? rUid = !string.IsNullOrWhiteSpace(resetExpr) ? (int?)EmitAccess(resetExpr, "Bool") : null;
                int? ldUid = !string.IsNullOrWhiteSpace(loadExpr) ? (int?)EmitAccess(loadExpr, "Bool") : null;
                int? cdUid = !string.IsNullOrWhiteSpace(cdExpr) ? (int?)EmitAccess(cdExpr, "Bool") : null;

                int partUid = AllocUid();
                int instUid = AllocUid();

                var part = new XElement(NsFlgNet + "Part",
                    new XAttribute("Name", counterName),
                    new XAttribute("Version", "1.0"),
                    new XAttribute("UId", partUid),
                    BuildInstanceElement(instanceRef, instUid),
                    new XElement(NsFlgNet + "TemplateValue",
                        new XAttribute("Name", "value_type"),
                        new XAttribute("Type", "Type"),
                        valType));
                _parts.Add(part);

                if (counterName == "CTU")
                {
                    ConnectFlow(entry, partUid, "CU");
                    if (rUid.HasValue) ConnectIdentToPin(rUid.Value, partUid, "R");
                    else ConnectOpenConToPin(partUid, "R");
                }
                else if (counterName == "CTD")
                {
                    ConnectFlow(entry, partUid, "CD");
                    if (ldUid.HasValue) ConnectIdentToPin(ldUid.Value, partUid, "LD");
                    else ConnectOpenConToPin(partUid, "LD");
                }
                else // CTUD
                {
                    ConnectFlow(entry, partUid, "CU");
                    if (cdUid.HasValue) ConnectIdentToPin(cdUid.Value, partUid, "CD");
                    else ConnectOpenConToPin(partUid, "CD");
                    if (rUid.HasValue) ConnectIdentToPin(rUid.Value, partUid, "R");
                    else ConnectOpenConToPin(partUid, "R");
                    if (ldUid.HasValue) ConnectIdentToPin(ldUid.Value, partUid, "LD");
                    else ConnectOpenConToPin(partUid, "LD");
                }

                ConnectIdentToPin(pvUid, partUid, "PV");
                if (cvUid.HasValue)
                    ConnectPinToIdent(partUid, "CV", cvUid.Value);
                else
                    ConnectPinToOpenCon(partUid, "CV");

                return partUid;
            }

            private int EmitFlipFlopPart(
                bool isSr,
                string operandTag,
                string setTag,
                LadLogicNode setLogic,
                string resetTag,
                LadLogicNode resetLogic,
                PinRef entry)
            {
                int opUid = EmitAccess(operandTag, "Bool");

                bool hasExplicitSet = setLogic != null || !string.IsNullOrWhiteSpace(setTag);
                bool hasExplicitReset = resetLogic != null || !string.IsNullOrWhiteSpace(resetTag);

                PinRef setPinSrc = hasExplicitSet
                    ? EmitAuxPinBranch(setLogic, setTag)
                    : entry;

                PinRef resetPinSrc = hasExplicitReset
                    ? EmitAuxPinBranch(resetLogic, resetTag)
                    : entry;

                int partUid = AllocUid();
                _parts.Add(new XElement(NsFlgNet + "Part",
                    new XAttribute("Name", isSr ? "Sr" : "Rs"),
                    new XAttribute("UId", partUid)));

                ConnectIdentToPin(opUid, partUid, "operand");
                if (isSr)
                {
                    ConnectFlow(setPinSrc, partUid, "s");
                    ConnectFlow(resetPinSrc, partUid, "r1");
                }
                else
                {
                    ConnectFlow(resetPinSrc, partUid, "r");
                    ConnectFlow(setPinSrc, partUid, "s1");
                }

                return partUid;
            }

            private PinRef EmitAuxPinBranch(LadLogicNode logic, string tag)
            {
                if (logic != null)
                    return EmitLogic(logic, PinRef.Powerrail);

                int accUid = EmitAccess(tag, "Bool");
                int contactUid = AllocUid();
                _parts.Add(new XElement(NsFlgNet + "Part",
                    new XAttribute("Name", "Contact"),
                    new XAttribute("UId", contactUid)));
                ConnectFlow(PinRef.Powerrail, contactUid, "in");
                ConnectIdentToPin(accUid, contactUid, "operand");
                return PinRef.Pin(contactUid, "out");
            }

            private int EmitCall(LadOutputNode node, PinRef entry)
            {
                string blockType = string.IsNullOrWhiteSpace(node.BlockType) ? "FB" : node.BlockType.Trim();
                bool isSysFb = string.Equals(blockType, "SystemFB", StringComparison.OrdinalIgnoreCase);
                string upperType = blockType.ToUpperInvariant();
                var parameters = node.Parameters ?? new List<LadCallParamSpec>();

                var boundUids = new Dictionary<LadCallParamSpec, int>();
                foreach (var p in parameters)
                {
                    if (!string.IsNullOrWhiteSpace(p.Value))
                    {
                        boundUids[p] = EmitAccess(p.Value, p.DataType);
                    }
                }

                int callUid = AllocUid();

                if (isSysFb)
                {
                    int instUid = AllocUid();
                    var part = new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", node.Block));
                    if (!string.IsNullOrWhiteSpace(node.Version))
                        part.Add(new XAttribute("Version", node.Version.Trim()));
                    part.Add(new XAttribute("UId", callUid));
                    part.Add(BuildInstanceElement(node.Instance, instUid));
                    _parts.Add(part);
                }
                else
                {
                    var callInfo = new XElement(NsFlgNet + "CallInfo",
                        new XAttribute("Name", node.Block),
                        new XAttribute("BlockType", upperType));

                    if (upperType == "FB")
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
                }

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
                    else if (isOutput)
                    {
                        ConnectPinToOpenCon(callUid, p.Name);
                    }
                    else
                    {
                        ConnectOpenConToPin(callUid, p.Name);
                    }
                }

                return callUid;
            }

            private XElement BuildInstanceElement(string instanceRef, int instUid)
            {
                string trimmed = (instanceRef ?? string.Empty).Trim();
                bool isLocal = trimmed.StartsWith("#");
                string clean = isLocal ? trimmed.Substring(1) : trimmed;

                var instEl = new XElement(NsFlgNet + "Instance",
                    new XAttribute("Scope", isLocal ? "LocalVariable" : "GlobalVariable"),
                    new XAttribute("UId", instUid));

                foreach (var compEl in BuildSymbolComponents(clean))
                {
                    instEl.Add(compEl);
                }
                return instEl;
            }

            private int EmitAccess(string expression, string expectedType = null)
            {
                int uid = AllocUid();
                XElement acc = BuildAccessElement(expression, expectedType, uid);
                _parts.Add(acc);
                return uid;
            }

            private XElement BuildAccessElement(string expression, string expectedType, int? uid)
            {
                string expr = (expression ?? string.Empty).Trim();

                // 1. Typed constant (T#3s, TIME#500ms, INT#10, WORD#16#0001)
                if (TypedConstantRegex.IsMatch(expr))
                {
                    var el = new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "TypedConstant"));
                    if (uid.HasValue) el.Add(new XAttribute("UId", uid.Value));
                    el.Add(new XElement(NsFlgNet + "Constant",
                        new XElement(NsFlgNet + "ConstantValue", expr)));
                    return el;
                }

                // 2. Boolean literal
                if (string.Equals(expr, "true", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(expr, "false", StringComparison.OrdinalIgnoreCase))
                {
                    var el = new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "LiteralConstant"));
                    if (uid.HasValue) el.Add(new XAttribute("UId", uid.Value));
                    el.Add(new XElement(NsFlgNet + "Constant",
                        new XElement(NsFlgNet + "ConstantType", "Bool"),
                        new XElement(NsFlgNet + "ConstantValue", expr.ToUpperInvariant())));
                    return el;
                }

                // 3. Numeric literal (Int / DInt / Real)
                if (IntLiteralRegex.IsMatch(expr))
                {
                    string cType = !string.IsNullOrWhiteSpace(expectedType) && StandardIecTypes.Contains(expectedType)
                        ? expectedType
                        : "Int";
                    var el = new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "LiteralConstant"));
                    if (uid.HasValue) el.Add(new XAttribute("UId", uid.Value));
                    el.Add(new XElement(NsFlgNet + "Constant",
                        new XElement(NsFlgNet + "ConstantType", cType),
                        new XElement(NsFlgNet + "ConstantValue", expr)));
                    return el;
                }

                if (RealLiteralRegex.IsMatch(expr))
                {
                    string cType = string.Equals(expectedType, "LReal", StringComparison.OrdinalIgnoreCase) ? "LReal" : "Real";
                    var el = new XElement(NsFlgNet + "Access",
                        new XAttribute("Scope", "LiteralConstant"));
                    if (uid.HasValue) el.Add(new XAttribute("UId", uid.Value));
                    el.Add(new XElement(NsFlgNet + "Constant",
                        new XElement(NsFlgNet + "ConstantType", cType),
                        new XElement(NsFlgNet + "ConstantValue", expr)));
                    return el;
                }

                // 4. LocalVariable (#name, #arr[#i], #word.%X0) vs GlobalVariable ("DB".Arr[DB.Idx].Field)
                bool isLocal = expr.StartsWith("#");
                string symbolPath = isLocal ? expr.Substring(1) : expr;
                var symbolEl = new XElement(NsFlgNet + "Symbol");
                foreach (var compEl in BuildSymbolComponents(symbolPath))
                {
                    symbolEl.Add(compEl);
                }

                var symAcc = new XElement(NsFlgNet + "Access",
                    new XAttribute("Scope", isLocal ? "LocalVariable" : "GlobalVariable"));
                if (uid.HasValue) symAcc.Add(new XAttribute("UId", uid.Value));
                symAcc.Add(symbolEl);
                return symAcc;
            }

            private List<XElement> BuildSymbolComponents(string symbolPath)
            {
                var result = new List<XElement>();
                foreach (string rawSeg in SplitSymbolSegments(symbolPath))
                {
                    string seg = rawSeg.Trim();
                    if (seg.Length == 0) continue;

                    // Bit/Byte/Word/DWord slice modifier attached to previous component (e.g. .%X0, .%B1)
                    Match sliceMatch = SliceModifierRegex.Match(seg);
                    if (sliceMatch.Success && result.Count > 0)
                    {
                        string sliceVal = sliceMatch.Groups[1].Value.ToLowerInvariant() + sliceMatch.Groups[2].Value;
                        result[result.Count - 1].Add(new XAttribute("SliceAccessModifier", sliceVal));
                        continue;
                    }

                    // Indexed array component (e.g. Steps[0] or Steps[DB_Plant.CurrentStep] or Matrix[0,1])
                    int openBracket = FindTopLevelChar(seg, '[');
                    if (openBracket > 0 && seg.EndsWith("]"))
                    {
                        string compName = UnquoteIdentifier(seg.Substring(0, openBracket).Trim());
                        string indexInner = seg.Substring(openBracket + 1, seg.Length - openBracket - 2).Trim();
                        var compEl = new XElement(NsFlgNet + "Component",
                            new XAttribute("Name", compName),
                            new XAttribute("AccessModifier", "Array"));

                        foreach (string idxExpr in SplitTopLevelCommas(indexInner))
                        {
                            // Nested array index Access has NO UId attribute in TIA Portal FlgNet/v4
                            compEl.Add(BuildAccessElement(idxExpr.Trim(), "DInt", uid: null));
                        }

                        result.Add(compEl);
                    }
                    else
                    {
                        result.Add(new XElement(NsFlgNet + "Component",
                            new XAttribute("Name", UnquoteIdentifier(seg))));
                    }
                }
                return result;
            }

            private static string UnquoteIdentifier(string s)
            {
                if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
                    return s.Substring(1, s.Length - 2);
                return s;
            }

            private static int FindTopLevelChar(string s, char target)
            {
                bool inQuotes = false;
                for (int i = 0; i < s.Length; i++)
                {
                    if (s[i] == '"') inQuotes = !inQuotes;
                    else if (!inQuotes && s[i] == target) return i;
                }
                return -1;
            }

            private static List<string> SplitTopLevelCommas(string s)
            {
                var parts = new List<string>();
                var current = new StringBuilder();
                bool inQuotes = false;
                int depth = 0;

                foreach (char c in s)
                {
                    if (c == '"') { inQuotes = !inQuotes; current.Append(c); continue; }
                    if (!inQuotes)
                    {
                        if (c == '[') depth++;
                        else if (c == ']' && depth > 0) depth--;
                        else if (c == ',' && depth == 0)
                        {
                            if (current.Length > 0) { parts.Add(current.ToString()); current.Clear(); }
                            continue;
                        }
                    }
                    current.Append(c);
                }

                if (current.Length > 0) parts.Add(current.ToString());
                return parts;
            }

            private static List<string> SplitSymbolSegments(string symbolPath)
            {
                var parts = new List<string>();
                var current = new StringBuilder();
                bool inQuotes = false;
                int bracketDepth = 0;

                foreach (char c in symbolPath)
                {
                    if (c == '"')
                    {
                        inQuotes = !inQuotes;
                        current.Append(c);
                        continue;
                    }
                    if (!inQuotes)
                    {
                        if (c == '[') bracketDepth++;
                        else if (c == ']' && bracketDepth > 0) bracketDepth--;
                        else if (c == '.' && bracketDepth == 0)
                        {
                            if (current.Length > 0)
                            {
                                parts.Add(current.ToString());
                                current.Clear();
                            }
                            continue;
                        }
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

            // A wire lists its source first: OpenCon precedes an unconnected input pin
            // and follows an unconnected output pin.
            private void ConnectOpenConToPin(int partUid, string pinName)
            {
                int wireUid = AllocUid();
                int openUid = AllocUid();
                _standaloneWires.Add(new XElement(NsFlgNet + "Wire",
                    new XAttribute("UId", wireUid),
                    new XElement(NsFlgNet + "OpenCon", new XAttribute("UId", openUid)),
                    new XElement(NsFlgNet + "NameCon",
                        new XAttribute("UId", partUid),
                        new XAttribute("Name", pinName))));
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
