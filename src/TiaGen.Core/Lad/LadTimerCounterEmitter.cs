using System.Xml.Linq;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Emits IEC timer and counter parts with their instance and pin wiring.</summary>
    internal sealed class LadTimerCounterEmitter
    {
        private readonly FlgNetGraph _graph;

        public LadTimerCounterEmitter(FlgNetGraph graph)
        {
            _graph = graph;
        }

        public int EmitTimerPart(
            string timerName,
            string instanceRef,
            string ptExpr,
            string etExpr,
            string resetExpr,
            PinRef entry)
        {
            int ptUid = _graph.EmitAccess(ptExpr, "Time");
            int? etUid = !string.IsNullOrWhiteSpace(etExpr) ? (int?)_graph.EmitAccess(etExpr, "Time") : null;
            int? rUid = (timerName == "TONR" && !string.IsNullOrWhiteSpace(resetExpr))
                ? (int?)_graph.EmitAccess(resetExpr, "Bool")
                : null;

            int partUid = _graph.AllocUid();
            int instUid = _graph.AllocUid();

            var part = new XElement(NsFlgNet + "Part",
                new XAttribute("Name", timerName),
                new XAttribute("Version", "1.0"),
                new XAttribute("UId", partUid),
                LadAccessBuilder.BuildInstanceElement(instanceRef, instUid),
                new XElement(NsFlgNet + "TemplateValue",
                    new XAttribute("Name", "time_type"),
                    new XAttribute("Type", "Type"),
                    "Time"));
            _graph.AddPart(part);

            _graph.ConnectFlow(entry, partUid, "IN");
            if (timerName == "TONR")
            {
                if (rUid.HasValue)
                    _graph.ConnectIdentToPin(rUid.Value, partUid, "R");
                else
                    _graph.ConnectOpenConToPin(partUid, "R");
            }
            _graph.ConnectIdentToPin(ptUid, partUid, "PT");
            if (etUid.HasValue)
                _graph.ConnectPinToIdent(partUid, "ET", etUid.Value);
            else
                _graph.ConnectPinToOpenCon(partUid, "ET");

            return partUid;
        }

        public int EmitCounterPart(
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
            int pvUid = _graph.EmitAccess(pvExpr, valType);
            int? cvUid = !string.IsNullOrWhiteSpace(cvExpr) ? (int?)_graph.EmitAccess(cvExpr, valType) : null;
            int? rUid = !string.IsNullOrWhiteSpace(resetExpr) ? (int?)_graph.EmitAccess(resetExpr, "Bool") : null;
            int? ldUid = !string.IsNullOrWhiteSpace(loadExpr) ? (int?)_graph.EmitAccess(loadExpr, "Bool") : null;
            int? cdUid = !string.IsNullOrWhiteSpace(cdExpr) ? (int?)_graph.EmitAccess(cdExpr, "Bool") : null;

            int partUid = _graph.AllocUid();
            int instUid = _graph.AllocUid();

            var part = new XElement(NsFlgNet + "Part",
                new XAttribute("Name", counterName),
                new XAttribute("Version", "1.0"),
                new XAttribute("UId", partUid),
                LadAccessBuilder.BuildInstanceElement(instanceRef, instUid),
                new XElement(NsFlgNet + "TemplateValue",
                    new XAttribute("Name", "value_type"),
                    new XAttribute("Type", "Type"),
                    valType));
            _graph.AddPart(part);

            if (counterName == "CTU")
            {
                _graph.ConnectFlow(entry, partUid, "CU");
                if (rUid.HasValue) _graph.ConnectIdentToPin(rUid.Value, partUid, "R");
                else _graph.ConnectOpenConToPin(partUid, "R");
            }
            else if (counterName == "CTD")
            {
                _graph.ConnectFlow(entry, partUid, "CD");
                if (ldUid.HasValue) _graph.ConnectIdentToPin(ldUid.Value, partUid, "LD");
                else _graph.ConnectOpenConToPin(partUid, "LD");
            }
            else // CTUD
            {
                _graph.ConnectFlow(entry, partUid, "CU");
                if (cdUid.HasValue) _graph.ConnectIdentToPin(cdUid.Value, partUid, "CD");
                else _graph.ConnectOpenConToPin(partUid, "CD");
                if (rUid.HasValue) _graph.ConnectIdentToPin(rUid.Value, partUid, "R");
                else _graph.ConnectOpenConToPin(partUid, "R");
                if (ldUid.HasValue) _graph.ConnectIdentToPin(ldUid.Value, partUid, "LD");
                else _graph.ConnectOpenConToPin(partUid, "LD");
            }

            _graph.ConnectIdentToPin(pvUid, partUid, "PV");
            if (cvUid.HasValue)
                _graph.ConnectPinToIdent(partUid, "CV", cvUid.Value);
            else
                _graph.ConnectPinToOpenCon(partUid, "CV");

            return partUid;
        }
    }
}
