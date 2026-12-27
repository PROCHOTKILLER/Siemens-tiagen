using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Emits EN/ENO box instructions (move, math, conversion, scaling). Returns the ENO pin.</summary>
    internal sealed class LadBoxInstructionEmitter
    {
        private readonly FlgNetGraph _graph;

        public LadBoxInstructionEmitter(FlgNetGraph graph)
        {
            _graph = graph;
        }

        public PinRef EmitMove(LadOutputNode node, PinRef entry)
        {
            int fromUid = _graph.EmitAccess(node.From, node.DataType);
            int toUid = _graph.EmitAccess(node.To, node.DataType);
            int partUid = _graph.AllocUid();

            _graph.AddPart(new XElement(NsFlgNet + "Part",
                new XAttribute("Name", "Move"),
                new XAttribute("UId", partUid),
                new XElement(NsFlgNet + "TemplateValue",
                    new XAttribute("Name", "Card"),
                    new XAttribute("Type", "Cardinality"),
                    "1")));

            _graph.ConnectFlow(entry, partUid, "en");
            _graph.ConnectIdentToPin(fromUid, partUid, "in");
            _graph.ConnectPinToIdent(partUid, "out1", toUid);
            return PinRef.Pin(partUid, "eno");
        }

        public PinRef EmitAddMul(string op, LadOutputNode node, PinRef entry)
        {
            string srcType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Int") : node.DataType;
            var operands = (node.Inputs != null && node.Inputs.Count >= 2)
                ? node.Inputs
                : new List<string> { node.In1, node.In2 };

            var inUids = operands.Select(expr => _graph.EmitAccess(expr, srcType)).ToList();
            int outUid = _graph.EmitAccess(node.Out ?? node.To, srcType);
            int partUid = _graph.AllocUid();

            string partName = op == "add" ? "Add" : "Mul";

            _graph.AddPart(new XElement(NsFlgNet + "Part",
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

            _graph.ConnectFlow(entry, partUid, "en");
            for (int i = 0; i < inUids.Count; i++)
            {
                _graph.ConnectIdentToPin(inUids[i], partUid, "in" + (i + 1).ToString(CultureInfo.InvariantCulture));
            }
            _graph.ConnectPinToIdent(partUid, "out", outUid);
            return PinRef.Pin(partUid, "eno");
        }

        // [WARNINGS AND CONSEQUENCES] MIN, MAX and LIMIT are versioned library instructions. Unlike the built-in
        // Add/Mul they use upper-case names and pins, lower-case template names and
        // DisabledENO="true". TIA Portal rejects the built-in form for them
        // ("ENO cannot be deactivated for the 'Max' instruction").
        public PinRef EmitMaxMin(string op, LadOutputNode node, PinRef entry)
        {
            string valueType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Int") : node.DataType;
            var operands = (node.Inputs != null && node.Inputs.Count >= 2)
                ? node.Inputs
                : new List<string> { node.In1, node.In2 };

            var inUids = operands.Select(expr => _graph.EmitAccess(expr, valueType)).ToList();
            int outUid = _graph.EmitAccess(node.Out ?? node.To, valueType);
            int partUid = _graph.AllocUid();

            _graph.AddPart(BuildLibraryInstruction(op == "max" ? "MAX" : "MIN", partUid, valueType, inUids.Count));

            _graph.ConnectFlow(entry, partUid, "en");
            for (int i = 0; i < inUids.Count; i++)
            {
                _graph.ConnectIdentToPin(inUids[i], partUid, "IN" + (i + 1).ToString(CultureInfo.InvariantCulture));
            }
            _graph.ConnectPinToIdent(partUid, "OUT", outUid);
            return PinRef.Pin(partUid, "eno");
        }

        public PinRef EmitSubDivMod(string op, LadOutputNode node, PinRef entry)
        {
            string srcType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Int") : node.DataType;
            int in1Uid = _graph.EmitAccess(node.In1, srcType);
            int in2Uid = _graph.EmitAccess(node.In2, srcType);
            int outUid = _graph.EmitAccess(node.Out ?? node.To, srcType);
            int partUid = _graph.AllocUid();
            string partName = op == "sub" ? "Sub" : op == "div" ? "Div" : "Mod";

            _graph.AddPart(new XElement(NsFlgNet + "Part",
                new XAttribute("Name", partName),
                new XAttribute("UId", partUid),
                new XElement(NsFlgNet + "TemplateValue",
                    new XAttribute("Name", "SrcType"),
                    new XAttribute("Type", "Type"),
                    srcType)));

            _graph.ConnectFlow(entry, partUid, "en");
            _graph.ConnectIdentToPin(in1Uid, partUid, "in1");
            _graph.ConnectIdentToPin(in2Uid, partUid, "in2");
            _graph.ConnectPinToIdent(partUid, "out", outUid);
            return PinRef.Pin(partUid, "eno");
        }

        public PinRef EmitLimit(LadOutputNode node, PinRef entry)
        {
            string valueType = string.IsNullOrWhiteSpace(node.DataType) ? (node.SrcType ?? "Real") : node.DataType;
            int minUid = _graph.EmitAccess(node.Min, valueType);
            int valUid = _graph.EmitAccess(node.Value, valueType);
            int maxUid = _graph.EmitAccess(node.Max, valueType);
            int outUid = _graph.EmitAccess(node.Out ?? node.To, valueType);
            int partUid = _graph.AllocUid();

            _graph.AddPart(BuildLibraryInstruction("LIMIT", partUid, valueType, null));

            _graph.ConnectFlow(entry, partUid, "en");
            _graph.ConnectIdentToPin(minUid, partUid, "MN");
            _graph.ConnectIdentToPin(valUid, partUid, "IN");
            _graph.ConnectIdentToPin(maxUid, partUid, "MX");
            _graph.ConnectPinToIdent(partUid, "OUT", outUid);
            return PinRef.Pin(partUid, "eno");
        }

        public PinRef EmitConvert(LadOutputNode node, PinRef entry)
        {
            string srcType = node.SrcType;
            string destType = node.DestType;
            int inUid = _graph.EmitAccess(node.From ?? node.In1 ?? node.Value, srcType);
            int outUid = _graph.EmitAccess(node.Out ?? node.To, destType);
            int partUid = _graph.AllocUid();

            _graph.AddPart(new XElement(NsFlgNet + "Part",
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

            _graph.ConnectFlow(entry, partUid, "en");
            _graph.ConnectIdentToPin(inUid, partUid, "in");
            _graph.ConnectPinToIdent(partUid, "out", outUid);
            return PinRef.Pin(partUid, "eno");
        }

        public PinRef EmitNormalizeScale(string op, LadOutputNode node, PinRef entry)
        {
            bool isNorm = op == "norm_x";
            string srcType = string.IsNullOrWhiteSpace(node.SrcType) ? (isNorm ? "Int" : "Real") : node.SrcType;
            string destType = string.IsNullOrWhiteSpace(node.DestType) ? "Real" : node.DestType;
            string rangeType = isNorm ? srcType : destType;

            int minUid = _graph.EmitAccess(node.Min, rangeType);
            int valUid = _graph.EmitAccess(node.Value, srcType);
            int maxUid = _graph.EmitAccess(node.Max, rangeType);
            int outUid = _graph.EmitAccess(node.Out ?? node.To, destType);
            int partUid = _graph.AllocUid();

            _graph.AddPart(new XElement(NsFlgNet + "Part",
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

            _graph.ConnectFlow(entry, partUid, "en");
            _graph.ConnectIdentToPin(minUid, partUid, "min");
            _graph.ConnectIdentToPin(valUid, partUid, "value");
            _graph.ConnectIdentToPin(maxUid, partUid, "max");
            _graph.ConnectPinToIdent(partUid, "out", outUid);
            return PinRef.Pin(partUid, "eno");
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
    }
}
