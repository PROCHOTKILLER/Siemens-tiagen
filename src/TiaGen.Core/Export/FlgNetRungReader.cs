using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Reconstructs the textual rungs of one FlgNet (LAD/FBD) network from its parts, calls and wires.
    /// </summary>
    internal sealed class FlgNetRungReader
    {
        private readonly Dictionary<string, string> _accesses = new Dictionary<string, string>();
        private readonly Dictionary<string, XElement> _parts = new Dictionary<string, XElement>();
        private readonly Dictionary<string, XElement> _calls = new Dictionary<string, XElement>();
        private readonly List<string> _partOrder = new List<string>();
        private readonly List<string> _callOrder = new List<string>();
        private readonly FlgNetWireMap _wires;
        private readonly FlgNetFlowEvaluator _flow;

        private FlgNetRungReader(XElement partsEl, XElement wiresEl)
        {
            ReadParts(partsEl);
            _wires = new FlgNetWireMap(wiresEl);
            _flow = new FlgNetFlowEvaluator(_accesses, _parts, _calls, _wires);
        }

        public static List<string> ReconstructFlgNetRungs(XElement flgNet)
        {
            XElement partsEl = flgNet.Elements().FirstOrDefault(e => e.Name.LocalName == "Parts");
            XElement wiresEl = flgNet.Elements().FirstOrDefault(e => e.Name.LocalName == "Wires");
            if (partsEl == null || wiresEl == null) return new List<string>();

            return new FlgNetRungReader(partsEl, wiresEl).BuildRungs();
        }

        private void ReadParts(XElement partsEl)
        {
            foreach (XElement el in partsEl.Elements())
            {
                string tag = el.Name.LocalName;
                string uid = el.Attribute("UId")?.Value;
                if (string.IsNullOrEmpty(uid)) continue;

                if (tag == "Access")
                {
                    _accesses[uid] = AccessFormatter.FormatAccessElement(el);
                }
                else if (tag == "Part")
                {
                    _parts[uid] = el;
                    _partOrder.Add(uid);
                }
                else if (tag == "Call")
                {
                    _calls[uid] = el;
                    _callOrder.Add(uid);
                }
            }
        }

        private List<string> BuildRungs()
        {
            var rungs = new List<string>();

            // Emit terminal parts in deterministic order
            foreach (string uid in _partOrder)
            {
                string rung = FormatPartRung(uid);
                if (rung != null) rungs.Add(rung);
            }

            // Emit FB / FC Calls
            foreach (string uid in _callOrder)
            {
                string rung = FormatCallRung(uid);
                if (rung != null) rungs.Add(rung);
            }

            return rungs;
        }

        /// <summary>Returns the rung for a terminal part, or null when the part does not form its own rung.</summary>
        private string FormatPartRung(string uid)
        {
            XElement el = _parts[uid];
            string name = el.Attribute("Name")?.Value ?? string.Empty;
            var negated = FlgNetFlowEvaluator.ReadNegatedPins(el);

            if (Is(name, "Coil") || Is(name, "SCoil") || Is(name, "RCoil"))
                return FormatCoilRung(uid, name, negated);
            if (Is(name, "Move"))
                return FormatMoveRung(uid, el);
            if (FlgNetFlowEvaluator.TimerParts.Contains(name) && !_wires.IsConsumed(uid))
                return FormatTimerRung(uid, el, name);
            if (FlgNetFlowEvaluator.CounterParts.Contains(name) && !_wires.IsConsumed(uid))
                return FormatCounterRung(uid, el, name, negated);
            if (!_wires.IsConsumed(uid) && !IsFlowOnlyPart(name))
                return FormatBoxRung(uid, el, name, negated);

            return null;
        }

        private static bool IsFlowOnlyPart(string name) =>
            Is(name, "Contact") ||
            Is(name, "O") ||
            Is(name, "A") ||
            Is(name, "X") ||
            Is(name, "Not") ||
            Is(name, "PBox") ||
            Is(name, "NBox") ||
            FlgNetFlowEvaluator.ComparatorSymbols.ContainsKey(name) ||
            Is(name, "InRange") ||
            Is(name, "OutRange");

        private string FormatCoilRung(string uid, string name, HashSet<string> negated)
        {
            string cond = _flow.EvalFlow(_wires.GetSource(uid, "in"), 0);
            string op = _flow.GetOperand(uid, "operand");
            string act = Is(name, "SCoil") ? $"SET({op})"
                : Is(name, "RCoil") ? $"RESET({op})"
                : negated.Contains("operand") ? $"NCOIL({op})" : $"COIL({op})";
            return WithCondition(cond, act);
        }

        private string FormatMoveRung(string uid, XElement el)
        {
            string cond = _flow.EvalFlow(_wires.GetSource(uid, "en"), 0);
            string from = _flow.GetOperand(uid, "in");
            int card = FlgNetFlowEvaluator.ReadCardinality(el, 1);
            var outs = Enumerable.Range(1, card).Select(i => _flow.GetOperand(uid, "out" + i)).ToList();
            string act = $"MOVE({from} -> {string.Join(", ", outs)})";
            return WithCondition(cond, act);
        }

        private string FormatTimerRung(string uid, XElement el, string name)
        {
            string cond = _flow.EvalFlow(_wires.GetSource(uid, "IN"), 0);
            string inst = FlgNetFlowEvaluator.FormatInstance(el);
            string pt = _flow.GetOperand(uid, "PT");
            string et = _flow.GetOperand(uid, "ET");
            string act = $"{name.ToUpperInvariant()}({inst}, PT:={pt}, ET=>{et})";
            return WithCondition(cond, act);
        }

        // [INTENT AND RATIONALE] Lists every wired pin, because a counter has several conditions (CU, CD, R, LD) instead of one.
        private string FormatCounterRung(string uid, XElement el, string name, HashSet<string> negated)
        {
            var args = new List<string> { FlgNetFlowEvaluator.FormatInstance(el) };
            AddInputArguments(uid, negated, args);
            AddOutputArguments(uid, args);
            return $"{name.ToUpperInvariant()}({string.Join(", ", args)})";
        }

        // Dynamic box formatter for any TIA instruction (MB_SERVER, NORM_X, SCALE_X, Add, Sub, SR, RS, Convert, etc.)
        private string FormatBoxRung(string uid, XElement el, string name, HashSet<string> negated)
        {
            bool hasEn = _wires.TryGetSource(uid, "en", out WireEnd enEnd);
            string cond = hasEn ? _flow.EvalFlow(enEnd, 0) : null;

            string inst = el.Elements().Any(e => e.Name.LocalName == "Instance") ? FlgNetFlowEvaluator.FormatInstance(el) : null;
            string header = !string.IsNullOrEmpty(inst) ? $"{name}({inst})" : name;

            var argsList = new List<string>();
            AddInputArguments(uid, negated, argsList);
            AddOutputArguments(uid, argsList);

            string act = $"{header}({string.Join(", ", argsList)})";
            return WithCondition(cond, act);
        }

        private void AddInputArguments(string uid, HashSet<string> negated, List<string> argsList)
        {
            if (!_wires.TryGetInputPins(uid, out List<string> inPins)) return;

            foreach (string pin in inPins)
            {
                if (Is(pin, "en"))
                    continue;

                if (_wires.TryGetSource(uid, pin, out WireEnd pSrc) &&
                    (pSrc.Kind == "POWERRAIL" || (pSrc.Kind == "PIN" && !Is(pSrc.Pin, "eno"))))
                {
                    string flowExpr = pSrc.Kind == "POWERRAIL" ? "TRUE" : (_flow.EvalFlow(pSrc, 0) ?? _flow.GetOperand(uid, pin));
                    argsList.Add($"{pin}:={flowExpr}");
                }
                else
                {
                    string val = _flow.GetOperand(uid, pin);
                    if (negated.Contains(pin) && val != "OPEN")
                        val = $"NOT {val}";
                    argsList.Add($"{pin}:={val}");
                }
            }
        }

        private void AddOutputArguments(string uid, List<string> argsList)
        {
            if (!_wires.TryGetOutputPins(uid, out List<string> outPins)) return;

            foreach (string pin in outPins)
            {
                if (Is(pin, "eno"))
                    continue;
                argsList.Add($"{pin}=>{_flow.GetOperand(uid, pin)}");
            }
        }

        private string FormatCallRung(string uid)
        {
            XElement el = _calls[uid];
            string cond = _flow.EvalFlow(_wires.GetSource(uid, "en"), 0);

            XElement ci = el.Elements().FirstOrDefault(e => e.Name.LocalName == "CallInfo");
            if (ci == null) return null;

            string bName = ci.Attribute("Name")?.Value ?? "?";
            string bType = ci.Attribute("BlockType")?.Value ?? "FB";
            string header = Is(bType, "FB")
                ? $"CALL {bName}({FlgNetFlowEvaluator.FormatInstance(ci)})"
                : $"CALL {bName}";

            var pList = new List<string>();
            foreach (XElement p in ci.Elements().Where(e => e.Name.LocalName == "Parameter"))
            {
                string pName = p.Attribute("Name")?.Value ?? "?";
                string sec = p.Attribute("Section")?.Value ?? "Input";
                string val = _flow.GetOperand(uid, pName);
                string arrow = (Is(sec, "Output") || Is(sec, "Return")) ? "=>" : ":=";
                pList.Add($"{pName}{arrow}{val}");
            }

            string callStr = $"{header}({string.Join(", ", pList)})";
            return WithCondition(cond, callStr);
        }

        private static string WithCondition(string cond, string act) =>
            string.IsNullOrEmpty(cond) ? act : $"IF ({cond}) -> {act}";

        private static bool Is(string value, string expected) =>
            string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
    }
}
