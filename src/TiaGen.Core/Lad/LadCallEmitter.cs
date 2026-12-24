using System;
using System.Collections.Generic;
using System.Xml.Linq;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Emits FB/FC calls and SystemFB instruction parts.</summary>
    internal sealed class LadCallEmitter
    {
        private readonly FlgNetGraph _graph;

        public LadCallEmitter(FlgNetGraph graph)
        {
            _graph = graph;
        }

        public int EmitCall(LadOutputNode node, PinRef entry)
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
                    boundUids[p] = _graph.EmitAccess(p.Value, p.DataType);
                }
            }

            int callUid = _graph.AllocUid();

            if (isSysFb)
            {
                int instUid = _graph.AllocUid();
                var part = new XElement(NsFlgNet + "Part",
                    new XAttribute("Name", node.Block));
                if (!string.IsNullOrWhiteSpace(node.Version))
                    part.Add(new XAttribute("Version", node.Version.Trim()));
                part.Add(new XAttribute("UId", callUid));
                part.Add(LadAccessBuilder.BuildInstanceElement(node.Instance, instUid));
                _graph.AddPart(part);
            }
            else
            {
                var callInfo = new XElement(NsFlgNet + "CallInfo",
                    new XAttribute("Name", node.Block),
                    new XAttribute("BlockType", upperType));

                if (upperType == "FB")
                {
                    int instUid = _graph.AllocUid();
                    callInfo.Add(LadAccessBuilder.BuildInstanceElement(node.Instance, instUid));
                }

                foreach (var p in parameters)
                {
                    callInfo.Add(new XElement(NsFlgNet + "Parameter",
                        new XAttribute("Name", p.Name),
                        new XAttribute("Section", p.Section),
                        new XAttribute("Type", LadDatatypes.NormalizeDatatype(p.DataType))));
                }

                _graph.AddPart(new XElement(NsFlgNet + "Call",
                    new XAttribute("UId", callUid),
                    callInfo));
            }

            _graph.ConnectFlow(entry, callUid, "en");

            foreach (var p in parameters)
            {
                bool isOutput = string.Equals(p.Section, "Output", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(p.Section, "Return", StringComparison.OrdinalIgnoreCase);

                if (boundUids.TryGetValue(p, out int valUid))
                {
                    if (isOutput)
                        _graph.ConnectPinToIdent(callUid, p.Name, valUid);
                    else
                        _graph.ConnectIdentToPin(valUid, callUid, p.Name);
                }
                else if (isOutput)
                {
                    _graph.ConnectPinToOpenCon(callUid, p.Name);
                }
                else
                {
                    _graph.ConnectOpenConToPin(callUid, p.Name);
                }
            }

            return callUid;
        }
    }
}
