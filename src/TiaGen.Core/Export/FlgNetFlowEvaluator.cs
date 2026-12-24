using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Resolves pin operands and evaluates the boolean power-flow expression that feeds a FlgNet pin.
    /// </summary>
    internal sealed class FlgNetFlowEvaluator
    {
        internal static readonly Dictionary<string, string> ComparatorSymbols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Eq"] = "==",
            ["Ne"] = "!=",
            ["Gt"] = ">",
            ["Ge"] = ">=",
            ["Lt"] = "<",
            ["Le"] = "<="
        };

        internal static readonly HashSet<string> TimerParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TON", "TOF", "TP", "TONR"
        };

        internal static readonly HashSet<string> CounterParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CTU", "CTD", "CTUD"
        };

        private readonly Dictionary<string, string> _accesses;
        private readonly Dictionary<string, XElement> _parts;
        private readonly Dictionary<string, XElement> _calls;
        private readonly FlgNetWireMap _wires;

        public FlgNetFlowEvaluator(
            Dictionary<string, string> accesses,
            Dictionary<string, XElement> parts,
            Dictionary<string, XElement> calls,
            FlgNetWireMap wires)
        {
            _accesses = accesses;
            _parts = parts;
            _calls = calls;
            _wires = wires;
        }

        public string GetOperand(string uid, string pin)
        {
            if (_wires.TryGetSource(uid, pin, out WireEnd s))
            {
                if (s.Kind == "IDENT")
                    return GetAccess(s.UId);
                if (s.Kind == "OPEN")
                    return "OPEN";
                if (s.Kind == "PIN")
                    return $"{GetSourceName(s.UId)}.{s.Pin}";
            }

            if (_wires.TryGetTargets(uid, pin, out List<WireEnd> tgts))
            {
                foreach (var t in tgts)
                {
                    if (t.Kind == "IDENT") return GetAccess(t.UId);
                    if (t.Kind == "OPEN") return "OPEN";
                }
            }
            return "?";
        }

        public static string FormatInstance(XElement parentEl)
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

        public static HashSet<string> ReadNegatedPins(XElement el) => new HashSet<string>(
            el.Elements().Where(e => e.Name.LocalName == "Negated").Select(e => e.Attribute("Name")?.Value ?? string.Empty),
            StringComparer.OrdinalIgnoreCase);

        public static int ReadCardinality(XElement el, int defaultCard)
        {
            string cardStr = el.Elements()
                .FirstOrDefault(e => e.Name.LocalName == "TemplateValue" && e.Attribute("Name")?.Value == "Card")?.Value;
            return int.TryParse(cardStr, out int card) && card > 0 ? card : defaultCard;
        }

        public string EvalFlow(WireEnd src, int depth)
        {
            if (depth > 48 || src.Kind == null || src.Kind == "POWERRAIL") return null;
            if (src.Kind != "PIN") return null;

            if (_calls.TryGetValue(src.UId, out XElement callBox) && IsEno(src.Pin))
                return EvalPin(src.UId, "en", depth);

            if (!_parts.TryGetValue(src.UId, out XElement el))
                return $"UId{src.UId}.{src.Pin}";

            if (IsEno(src.Pin))
                return EvalPin(src.UId, "en", depth);

            return EvalPart(src, el, depth);
        }

        private string EvalPart(WireEnd src, XElement el, int depth)
        {
            string name = el.Attribute("Name")?.Value ?? string.Empty;
            var negated = ReadNegatedPins(el);

            if (Is(name, "Contact"))
                return EvalContact(src, negated, depth);
            if (Is(name, "O") || Is(name, "A") || Is(name, "X"))
                return EvalGate(src, el, name, negated, depth);
            if (Is(name, "Not"))
            {
                string prev = EvalPin(src.UId, "in", depth);
                return string.IsNullOrEmpty(prev) ? "NOT(TRUE)" : $"NOT({prev})";
            }
            if (Is(name, "PBox") || Is(name, "NBox"))
                return EvalEdge(src, name, depth);
            if (ComparatorSymbols.TryGetValue(name, out string sym))
                return EvalComparator(src, sym, depth);
            if (Is(name, "InRange") || Is(name, "OutRange"))
                return EvalRange(src, name, depth);
            if (Is(name, "Sr") || Is(name, "Rs"))
                return EvalFlipFlop(src, name, depth);
            if (TimerParts.Contains(name))
                return EvalTimer(src, el, name, depth);
            if (CounterParts.Contains(name))
                return EvalCounter(src, el, name, depth);

            return $"{name}({src.UId}).{src.Pin}";
        }

        private string EvalContact(WireEnd src, HashSet<string> negated, int depth)
        {
            string op = GetOperand(src.UId, "operand");
            string term = negated.Contains("operand") ? $"NOT {op}" : op;
            string prev = EvalPin(src.UId, "in", depth);
            return string.IsNullOrEmpty(prev) ? term : $"{prev} AND {term}";
        }

        private string EvalGate(WireEnd src, XElement el, string name, HashSet<string> negated, int depth)
        {
            int card = ReadCardinality(el, 2);
            string joinOp = Is(name, "O") ? " OR " : Is(name, "X") ? " XOR " : " AND ";

            var branches = new List<string>();
            for (int i = 1; i <= card; i++)
            {
                string inPin = "in" + i.ToString(CultureInfo.InvariantCulture);
                if (_wires.TryGetSource(src.UId, inPin, out WireEnd bEnd))
                {
                    string b = bEnd.Kind == "IDENT" ? GetAccess(bEnd.UId) : EvalFlow(bEnd, depth + 1);
                    if (!string.IsNullOrEmpty(b))
                        branches.Add(negated.Contains(inPin) ? $"NOT {b}" : b);
                }
            }

            if (branches.Count == 0) return null;
            return branches.Count == 1 ? branches[0] : "(" + string.Join(joinOp, branches) + ")";
        }

        private string EvalEdge(WireEnd src, string name, int depth)
        {
            string bit = GetOperand(src.UId, "bit");
            string trig = (Is(name, "PBox") ? "P_TRIG" : "N_TRIG") + $"({bit})";
            string prev = EvalPin(src.UId, "in", depth);
            return string.IsNullOrEmpty(prev) ? trig : $"({prev} AND {trig})";
        }

        private string EvalComparator(WireEnd src, string sym, int depth)
        {
            string left = GetOperand(src.UId, "in1");
            string right = GetOperand(src.UId, "in2");
            string cmp = $"({left} {sym} {right})";
            string prev = EvalPin(src.UId, "pre", depth);
            return string.IsNullOrEmpty(prev) ? cmp : $"{prev} AND {cmp}";
        }

        private string EvalRange(WireEnd src, string name, int depth)
        {
            string min = GetOperand(src.UId, "min");
            string val = GetOperand(src.UId, "in");
            string max = GetOperand(src.UId, "max");
            string rng = $"{name.ToUpperInvariant()}({min}..{max}, {val})";
            string prev = EvalPin(src.UId, "pre", depth);
            return string.IsNullOrEmpty(prev) ? rng : $"{prev} AND {rng}";
        }

        private string EvalFlipFlop(WireEnd src, string name, int depth)
        {
            string op = GetOperand(src.UId, "operand");
            string sPin = Is(name, "Sr") ? "s" : "s1";
            string rPin = Is(name, "Sr") ? "r1" : "r";
            string sExpr = EvalPin(src.UId, sPin, depth) ?? "TRUE";
            string rExpr = EvalPin(src.UId, rPin, depth) ?? "FALSE";
            return $"{name.ToUpperInvariant()}({op}, S:={sExpr}, R:={rExpr}).{src.Pin}";
        }

        private string EvalTimer(WireEnd src, XElement el, string name, int depth)
        {
            string inst = FormatInstance(el);
            string pt = GetOperand(src.UId, "PT");
            string prev = EvalPin(src.UId, "IN", depth);
            string tStr = $"{name.ToUpperInvariant()}({inst}, PT:={pt}).{src.Pin}";
            return string.IsNullOrEmpty(prev) ? tStr : $"({prev} -> {tStr})";
        }

        private string EvalCounter(WireEnd src, XElement el, string name, int depth)
        {
            string inst = FormatInstance(el);
            string pv = GetOperand(src.UId, "PV");
            string cv = GetOperand(src.UId, "CV");
            string inPinName = Is(name, "CTD") ? "CD" : "CU";
            string prev = EvalPin(src.UId, inPinName, depth);
            string cStr = $"{name.ToUpperInvariant()}({inst}, PV:={pv}, CV=>{cv}).{src.Pin}";
            return string.IsNullOrEmpty(prev) ? cStr : $"({prev} -> {cStr})";
        }

        private string EvalPin(string uid, string pin, int depth) => EvalFlow(_wires.GetSource(uid, pin), depth + 1);

        private string GetAccess(string uid) => _accesses.TryGetValue(uid, out string v) ? v : "?";

        private string GetSourceName(string uid)
        {
            if (_parts.TryGetValue(uid, out XElement pEl))
                return pEl.Attribute("Name")?.Value ?? $"UId{uid}";

            return _calls.TryGetValue(uid, out XElement cEl)
                ? (cEl.Elements().FirstOrDefault(e => e.Name.LocalName == "CallInfo")?.Attribute("Name")?.Value ?? $"Call{uid}")
                : $"UId{uid}";
        }

        private static bool IsEno(string pin) => Is(pin, "eno");

        private static bool Is(string value, string expected) =>
            string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
    }
}
