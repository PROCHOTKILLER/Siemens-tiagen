using System;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Formats SimaticML Access and Component elements into their textual operand notation.
    /// </summary>
    internal static class AccessFormatter
    {
        internal static string FormatComponentElement(XElement comp)
        {
            string name = comp.Attribute("Name")?.Value ?? string.Empty;
            var sb = new StringBuilder(name);

            // Preserve array indexing inside <Component Name="Tablica_in"><Token Text="["/><Access .../><Token Text="]"/></Component>
            if (comp.HasElements)
            {
                bool hasBracketTokens = comp.Elements().Any(e => e.Name.LocalName == "Token");
                if (hasBracketTokens)
                {
                    StructuredTextReconstructor.AppendStructuredTextChildren(comp, sb);
                }
                else
                {
                    // FlgNet array access: <Component Name="Arr" AccessModifier="Array"><Access .../></Component>
                    var idxAccesses = comp.Elements()
                        .Where(e => e.Name.LocalName == "Access")
                        .Select(FormatAccessElement)
                        .ToList();
                    if (idxAccesses.Count > 0)
                        sb.Append('[').Append(string.Join(", ", idxAccesses)).Append(']');
                }
            }

            // Preserve bit/byte/word slice access (e.g. SliceAccessModifier="x0" -> .%X0)
            string slice = comp.Attribute("SliceAccessModifier")?.Value;
            if (!string.IsNullOrEmpty(slice) && !string.Equals(slice, "none", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(".%").Append(slice.ToUpperInvariant());
            }

            return sb.ToString();
        }

        internal static string FormatAccessElement(XElement accessEl)
        {
            string scope = accessEl.Attribute("Scope")?.Value ?? string.Empty;

            if (string.Equals(scope, "Call", StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder();
                StructuredTextReconstructor.AppendStructuredTextChildren(accessEl, sb);
                if (sb.Length > 0) return sb.ToString();
            }

            XElement sym = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Symbol");
            if (sym != null)
                return FormatSymbol(sym, scope);

            XElement cst = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Constant");
            if (cst != null)
            {
                string val = cst.Elements().FirstOrDefault(e => e.Name.LocalName == "ConstantValue")?.Value;
                if (!string.IsNullOrEmpty(val)) return val;

                // System / Hardware / User constants: <Constant Name="Line1_VFD1~PROFINET_interface~Standard_telegram_1" />
                string cName = cst.Attribute("Name")?.Value;
                if (!string.IsNullOrEmpty(cName))
                    return string.Equals(scope, "LocalConstant", StringComparison.OrdinalIgnoreCase) ? "#" + cName : cName;
            }

            XElement call = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "CallInfo");
            if (call != null) return call.Attribute("Name")?.Value ?? "?";

            XElement instr = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Instruction");
            if (instr != null)
            {
                var sb = new StringBuilder(instr.Attribute("Name")?.Value ?? string.Empty);
                StructuredTextReconstructor.AppendStructuredTextChildren(instr, sb);
                return sb.ToString();
            }

            return "?";
        }

        private static string FormatSymbol(XElement sym, string scope)
        {
            var comps = sym.Elements()
                .Where(e => e.Name.LocalName == "Component")
                .Select(FormatComponentElement)
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();

            // Append trailing <Address BitOffset="..."/> slice when present without SliceAccessModifier
            string joined = string.Join(".", comps);
            XElement addr = sym.Elements().FirstOrDefault(e => e.Name.LocalName == "Address");
            if (addr != null)
            {
                string area = addr.Attribute("Area")?.Value;
                string type = addr.Attribute("Type")?.Value;
                string bitOff = addr.Attribute("BitOffset")?.Value;
                if (string.Equals(area, "None", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(type, "Bool", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(bitOff) &&
                    joined.IndexOf(".%X", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    joined = $"{joined}.%X{bitOff}";
                }
            }

            return string.Equals(scope, "LocalVariable", StringComparison.OrdinalIgnoreCase)
                ? "#" + joined
                : joined;
        }
    }
}
