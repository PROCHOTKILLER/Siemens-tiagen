using System.Collections.Generic;
using System.Xml.Linq;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Parts, wires and the UId counter of one FlgNet network, shared by all emitters.</summary>
    internal sealed class FlgNetGraph
    {
        private int _nextUid = 21;
        private readonly List<XElement> _parts = new List<XElement>();
        private readonly List<string> _wireOrder = new List<string>();
        private readonly Dictionary<string, List<XElement>> _wiresBySourceKey = new Dictionary<string, List<XElement>>();
        private readonly List<XElement> _standaloneWires = new List<XElement>();

        public int AllocUid() => _nextUid++;

        public void AddPart(XElement part) => _parts.Add(part);

        public int EmitAccess(string expression, string expectedType = null)
        {
            int uid = AllocUid();
            XElement acc = LadAccessBuilder.BuildAccessElement(expression, expectedType, uid);
            _parts.Add(acc);
            return uid;
        }

        public void ConnectFlow(PinRef source, int targetUid, string targetPin)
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

        public void ConnectIdentToPin(int accessUid, int partUid, string pinName)
        {
            _standaloneWires.Add(new XElement(NsFlgNet + "Wire",
                new XAttribute("UId", AllocUid()),
                new XElement(NsFlgNet + "IdentCon", new XAttribute("UId", accessUid)),
                new XElement(NsFlgNet + "NameCon",
                    new XAttribute("UId", partUid),
                    new XAttribute("Name", pinName))));
        }

        public void ConnectPinToIdent(int partUid, string pinName, int accessUid)
        {
            _standaloneWires.Add(new XElement(NsFlgNet + "Wire",
                new XAttribute("UId", AllocUid()),
                new XElement(NsFlgNet + "NameCon",
                    new XAttribute("UId", partUid),
                    new XAttribute("Name", pinName)),
                new XElement(NsFlgNet + "IdentCon", new XAttribute("UId", accessUid))));
        }

        // [ALGORITHM AND MATH] A wire lists its source first: OpenCon precedes an unconnected input pin
        // and follows an unconnected output pin.
        public void ConnectOpenConToPin(int partUid, string pinName)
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

        public void ConnectPinToOpenCon(int partUid, string pinName)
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
    }
}
