using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Builds Access, Instance and symbol Component elements from operand expressions.</summary>
    internal static class LadAccessBuilder
    {
        private static readonly Regex TypedConstantRegex = new Regex(@"^[A-Za-z][A-Za-z0-9_]*#", RegexOptions.Compiled);
        private static readonly Regex IntLiteralRegex = new Regex(@"^-?\d+$", RegexOptions.Compiled);
        private static readonly Regex RealLiteralRegex = new Regex(@"^-?\d+\.\d+([eE][+-]?\d+)?$", RegexOptions.Compiled);
        private static readonly Regex SliceModifierRegex = new Regex(@"^%([XBWD])(\d+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static XElement BuildInstanceElement(string instanceRef, int instUid)
        {
            string trimmed = (instanceRef ?? string.Empty).Trim();
            bool isLocal = trimmed.StartsWith("#", StringComparison.Ordinal);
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

        public static XElement BuildAccessElement(string expression, string expectedType, int? uid)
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
                string cType = !string.IsNullOrWhiteSpace(expectedType) && LadDatatypes.StandardIecTypes.Contains(expectedType)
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
            bool isLocal = expr.StartsWith("#", StringComparison.Ordinal);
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

        private static List<XElement> BuildSymbolComponents(string symbolPath)
        {
            var result = new List<XElement>();
            foreach (string rawSeg in LadSymbolParser.SplitSymbolSegments(symbolPath))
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
                int openBracket = LadSymbolParser.FindTopLevelChar(seg, '[');
                if (openBracket > 0 && seg.EndsWith("]", StringComparison.Ordinal))
                {
                    string compName = LadSymbolParser.UnquoteIdentifier(seg.Substring(0, openBracket).Trim());
                    string indexInner = seg.Substring(openBracket + 1, seg.Length - openBracket - 2).Trim();
                    var compEl = new XElement(NsFlgNet + "Component",
                        new XAttribute("Name", compName),
                        new XAttribute("AccessModifier", "Array"));

                    foreach (string idxExpr in LadSymbolParser.SplitTopLevelCommas(indexInner))
                    {
                        // [WARNINGS AND CONSEQUENCES] Nested array index Access has NO UId attribute in TIA Portal FlgNet/v4
                        compEl.Add(BuildAccessElement(idxExpr.Trim(), "DInt", uid: null));
                    }

                    result.Add(compEl);
                }
                else
                {
                    result.Add(new XElement(NsFlgNet + "Component",
                        new XAttribute("Name", LadSymbolParser.UnquoteIdentifier(seg))));
                }
            }
            return result;
        }
    }
}
