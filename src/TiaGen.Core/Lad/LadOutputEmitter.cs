using System;
using System.Xml.Linq;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Dispatches rung outputs and chains their 'then' outputs through EN/ENO.</summary>
    internal sealed class LadOutputEmitter
    {
        private readonly FlgNetGraph _graph;
        private readonly LadLogicEmitter _logic;
        private readonly LadTimerCounterEmitter _timersAndCounters;
        private readonly LadBoxInstructionEmitter _boxes;
        private readonly LadCallEmitter _calls;

        public LadOutputEmitter(FlgNetGraph graph, LadLogicEmitter logic, LadTimerCounterEmitter timersAndCounters)
        {
            _graph = graph;
            _logic = logic;
            _timersAndCounters = timersAndCounters;
            _boxes = new LadBoxInstructionEmitter(graph);
            _calls = new LadCallEmitter(graph);
        }

        public void EmitOutput(LadOutputNode node, PinRef entry)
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
                    int accUid = _graph.EmitAccess(node.Tag);
                    int partUid = _graph.AllocUid();
                    string partName = op == "set" ? "SCoil" : op == "reset" ? "RCoil" : "Coil";
                    var part = new XElement(NsFlgNet + "Part",
                        new XAttribute("Name", partName),
                        new XAttribute("UId", partUid));
                    if (op == "ncoil")
                        part.Add(new XElement(NsFlgNet + "Negated", new XAttribute("Name", "operand")));
                    _graph.AddPart(part);

                    _graph.ConnectFlow(entry, partUid, "in");
                    _graph.ConnectIdentToPin(accUid, partUid, "operand");
                    chainExit = PinRef.Pin(partUid, "out");
                    break;
                }

                case "sr":
                case "rs":
                {
                    int ffUid = _logic.EmitFlipFlopPart(op == "sr", node.Tag, node.Set, node.SetLogic, node.Reset, node.ResetLogic, entry);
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
                    chainExit = _boxes.EmitMove(node, entry);
                    break;
                }

                case "ton":
                case "tof":
                case "tp":
                case "tonr":
                {
                    int timerUid = _timersAndCounters.EmitTimerPart(op.ToUpperInvariant(), node.Instance, node.Pt, node.Et, node.Reset, entry);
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
                    chainExit = _boxes.EmitAddMul(op, node, entry);
                    break;
                }

                case "max":
                case "min":
                {
                    chainExit = _boxes.EmitMaxMin(op, node, entry);
                    break;
                }

                case "sub":
                case "div":
                case "mod":
                {
                    chainExit = _boxes.EmitSubDivMod(op, node, entry);
                    break;
                }

                case "limit":
                {
                    chainExit = _boxes.EmitLimit(node, entry);
                    break;
                }

                case "convert":
                {
                    chainExit = _boxes.EmitConvert(node, entry);
                    break;
                }

                case "norm_x":
                case "scale_x":
                {
                    chainExit = _boxes.EmitNormalizeScale(op, node, entry);
                    break;
                }

                case "call":
                {
                    int callUid = _calls.EmitCall(node, entry);
                    chainExit = PinRef.Pin(callUid, "eno");
                    break;
                }

                default:
                    throw new NotSupportedException(TextFormat.Format(CoreText.Lad_UnsupportedOutputOp, node.Op));
            }

            if (chainExit.HasValue && node.Then != null && node.Then.Count > 0)
            {
                foreach (var next in node.Then)
                {
                    EmitOutput(next, chainExit.Value);
                }
            }
        }

        private void EmitCoilFromPin(PinRef sourcePin, string coilTag)
        {
            int qAccUid = _graph.EmitAccess(coilTag);
            int coilUid = _graph.AllocUid();
            _graph.AddPart(new XElement(NsFlgNet + "Part",
                new XAttribute("Name", "Coil"),
                new XAttribute("UId", coilUid)));

            _graph.ConnectFlow(sourcePin, coilUid, "in");
            _graph.ConnectIdentToPin(qAccUid, coilUid, "operand");
        }
    }
}
