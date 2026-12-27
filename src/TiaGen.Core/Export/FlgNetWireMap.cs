using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Indexes the wires of one FlgNet network by source pin, target pin and part.
    /// </summary>
    internal sealed class FlgNetWireMap
    {
        private readonly Dictionary<string, WireEnd> _pinSource = new Dictionary<string, WireEnd>();
        private readonly Dictionary<string, List<WireEnd>> _pinTargets = new Dictionary<string, List<WireEnd>>();
        private readonly HashSet<string> _consumedParts = new HashSet<string>();
        private readonly Dictionary<string, List<string>> _partInputPins = new Dictionary<string, List<string>>();
        private readonly Dictionary<string, List<string>> _partOutputPins = new Dictionary<string, List<string>>();

        public FlgNetWireMap(XElement wiresEl)
        {
            foreach (XElement wire in wiresEl.Elements().Where(e => e.Name.LocalName == "Wire"))
            {
                AddWire(wire);
            }
        }

        public bool TryGetSource(string uid, string pin, out WireEnd source) =>
            _pinSource.TryGetValue(PinKey(uid, pin), out source);

        /// <summary>Returns the source feeding the pin, or a default end (null Kind) when the pin is not wired.</summary>
        public WireEnd GetSource(string uid, string pin)
        {
            _pinSource.TryGetValue(PinKey(uid, pin), out WireEnd source);
            return source;
        }

        public bool TryGetTargets(string uid, string pin, out List<WireEnd> targets) =>
            _pinTargets.TryGetValue(PinKey(uid, pin), out targets);

        public bool IsConsumed(string uid) => _consumedParts.Contains(uid);

        public bool TryGetInputPins(string uid, out List<string> pins) => _partInputPins.TryGetValue(uid, out pins);

        public bool TryGetOutputPins(string uid, out List<string> pins) => _partOutputPins.TryGetValue(uid, out pins);

        private void AddWire(XElement wire)
        {
            var nodes = wire.Elements().ToList();
            if (nodes.Count < 2) return;

            WireEnd src = ParseWireNode(nodes[0]);
            if (src.Kind == null) return;

            if (src.Kind == "PIN")
                RecordPin(_partOutputPins, src.UId, src.Pin);

            for (int i = 1; i < nodes.Count; i++)
            {
                WireEnd dst = ParseWireNode(nodes[i]);
                if (dst.Kind == null) continue;

                if (dst.Kind == "PIN")
                {
                    RecordPin(_partInputPins, dst.UId, dst.Pin);
                    _pinSource[PinKey(dst.UId, dst.Pin)] = src;
                    if (src.Kind == "PIN")
                    {
                        // [WARNINGS AND CONSEQUENCES] Do NOT mark ENO-chained action boxes (Move, Math, MB_SERVER, etc.) as consumed;
                        // they must still be emitted as standalone rungs even when their 'eno' feeds the next box!
                        if (!string.Equals(src.Pin, "eno", StringComparison.OrdinalIgnoreCase))
                            _consumedParts.Add(src.UId);
                        AddTarget(_pinTargets, PinKey(src.UId, src.Pin), dst);
                    }
                }
                else if (src.Kind == "PIN")
                {
                    AddTarget(_pinTargets, PinKey(src.UId, src.Pin), dst);
                }
            }
        }

        private static void RecordPin(Dictionary<string, List<string>> map, string uid, string pin)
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
