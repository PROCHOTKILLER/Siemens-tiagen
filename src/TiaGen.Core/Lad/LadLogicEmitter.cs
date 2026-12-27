using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Emits the logic tree of a rung, including flip-flops with their auxiliary branches.</summary>
    internal sealed class LadLogicEmitter
    {
        private readonly FlgNetGraph _graph;
        private readonly LadTimerCounterEmitter _timersAndCounters;

        public LadLogicEmitter(FlgNetGraph graph, LadTimerCounterEmitter timersAndCounters)
        {
            _graph = graph;
            _timersAndCounters = timersAndCounters;
        }

        public PinRef EmitLogic(LadLogicNode node, PinRef entry)
        {
            string op = node.Op.ToLowerInvariant();
            switch (op)
            {
                case "no":
                case "nc":
                {
                    int accUid = _graph.EmitAccess(node.Tag);
                    int partUid = _graph.AllocUid();
                    var part = new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", "Contact"),
                        new XAttribute("UId", partUid));
                    if (op == "nc")
                        part.Add(new XElement(NsFlgNet + "Negated", new XAttribute("Name", "operand")));
                    _graph.AddPart(part);

                    _graph.ConnectFlow(entry, partUid, "in");
                    _graph.ConnectIdentToPin(accUid, partUid, "operand");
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
                    int partUid = _graph.AllocUid();
                    _graph.AddPart(new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", "Not"),
                        new XAttribute("UId", partUid)));
                    _graph.ConnectFlow(curr, partUid, "in");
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
                    int orUid = _graph.AllocUid();
                    var branchExits = new List<PinRef>();
                    foreach (var item in node.Items)
                        branchExits.Add(EmitLogic(item, entry));

                    _graph.AddPart(new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", "O"),
                        new XAttribute("UId", orUid),
                        new XElement(NsFlgNet + "TemplateValue",
                            new XAttribute("Name", "Card"),
                            new XAttribute("Type", "Cardinality"),
                            branchExits.Count.ToString(CultureInfo.InvariantCulture))));

                    for (int i = 0; i < branchExits.Count; i++)
                    {
                        _graph.ConnectFlow(branchExits[i], orUid, "in" + (i + 1).ToString(CultureInfo.InvariantCulture));
                    }
                    return PinRef.Pin(orUid, "out");
                }

                case "p_trig":
                case "n_trig":
                {
                    int memUid = _graph.EmitAccess(node.Mem);
                    int partUid = _graph.AllocUid();
                    _graph.AddPart(new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", op == "p_trig" ? "PBox" : "NBox"),
                        new XAttribute("UId", partUid)));

                    _graph.ConnectFlow(entry, partUid, "in");
                    _graph.ConnectIdentToPin(memUid, partUid, "bit");
                    return PinRef.Pin(partUid, "out");
                }

                case "cmp":
                {
                    string srcType = string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType;
                    int leftUid = _graph.EmitAccess(node.Left, srcType);
                    int rightUid = _graph.EmitAccess(node.Right, srcType);
                    int partUid = _graph.AllocUid();

                    _graph.AddPart(new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", MapComparatorPartName(node.Cmp)),
                        new XAttribute("UId", partUid),
                        new XElement(NsFlgNet + "TemplateValue",
                            new XAttribute("Name", "SrcType"),
                            new XAttribute("Type", "Type"),
                            srcType)));

                    _graph.ConnectFlow(entry, partUid, "pre");
                    _graph.ConnectIdentToPin(leftUid, partUid, "in1");
                    _graph.ConnectIdentToPin(rightUid, partUid, "in2");
                    return PinRef.Pin(partUid, "out");
                }

                case "in_range":
                case "out_range":
                {
                    string srcType = string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType;
                    int minUid = _graph.EmitAccess(node.Min, srcType);
                    int valUid = _graph.EmitAccess(node.Value, srcType);
                    int maxUid = _graph.EmitAccess(node.Max, srcType);
                    int partUid = _graph.AllocUid();

                    _graph.AddPart(new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", op == "in_range" ? "InRange" : "OutRange"),
                        new XAttribute("UId", partUid),
                        new XElement(NsFlgNet + "TemplateValue",
                            new XAttribute("Name", "SrcType"),
                            new XAttribute("Type", "Type"),
                            srcType)));

                    _graph.ConnectFlow(entry, partUid, "pre");
                    _graph.ConnectIdentToPin(minUid, partUid, "min");
                    _graph.ConnectIdentToPin(valUid, partUid, "in");
                    _graph.ConnectIdentToPin(maxUid, partUid, "max");
                    return PinRef.Pin(partUid, "out");
                }

                case "ton":
                case "tof":
                case "tp":
                case "tonr":
                {
                    int timerUid = _timersAndCounters.EmitTimerPart(op.ToUpperInvariant(), node.Instance, node.Pt, node.Et, node.Reset, entry);
                    return PinRef.Pin(timerUid, "Q");
                }

                case "ctu":
                case "ctd":
                case "ctud":
                {
                    int cntUid = _timersAndCounters.EmitCounterPart(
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
                    throw new NotSupportedException(TextFormat.Format(CoreText.Lad_UnsupportedLogicOp, node.Op));
            }
        }

        public int EmitFlipFlopPart(
            bool isSr,
            string operandTag,
            string setTag,
            LadLogicNode setLogic,
            string resetTag,
            LadLogicNode resetLogic,
            PinRef entry)
        {
            int opUid = _graph.EmitAccess(operandTag, "Bool");

            bool hasExplicitSet = setLogic != null || !string.IsNullOrWhiteSpace(setTag);
            bool hasExplicitReset = resetLogic != null || !string.IsNullOrWhiteSpace(resetTag);

            PinRef setPinSrc = hasExplicitSet
                ? EmitAuxPinBranch(setLogic, setTag)
                : entry;

            PinRef resetPinSrc = hasExplicitReset
                ? EmitAuxPinBranch(resetLogic, resetTag)
                : entry;

            int partUid = _graph.AllocUid();
            _graph.AddPart(new XElement(NsFlgNet + "Part",
                new XAttribute("Name", isSr ? "Sr" : "Rs"),
                new XAttribute("UId", partUid)));

            _graph.ConnectIdentToPin(opUid, partUid, "operand");
            if (isSr)
            {
                _graph.ConnectFlow(setPinSrc, partUid, "s");
                _graph.ConnectFlow(resetPinSrc, partUid, "r1");
            }
            else
            {
                _graph.ConnectFlow(resetPinSrc, partUid, "r");
                _graph.ConnectFlow(setPinSrc, partUid, "s1");
            }

            return partUid;
        }

        private PinRef EmitAuxPinBranch(LadLogicNode logic, string tag)
        {
            if (logic != null)
                return EmitLogic(logic, PinRef.Powerrail);

            int accUid = _graph.EmitAccess(tag, "Bool");
            int contactUid = _graph.AllocUid();
            _graph.AddPart(new XElement(NsFlgNet + "Part",
                new XAttribute("Name", "Contact"),
                new XAttribute("UId", contactUid)));
            _graph.ConnectFlow(PinRef.Powerrail, contactUid, "in");
            _graph.ConnectIdentToPin(accUid, contactUid, "operand");
            return PinRef.Pin(contactUid, "out");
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
                default: throw new NotSupportedException(TextFormat.Format(CoreText.Lad_UnsupportedComparator, cmp));
            }
        }
    }
}
