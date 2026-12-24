using System;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace TiaGen.Core.Export
{
    /// <summary>
    /// Rebuilds SCL source text from a SimaticML StructuredText element tree.
    /// </summary>
    internal static class StructuredTextReconstructor
    {
        internal static string ReconstructStructuredText(XElement stEl)
        {
            var sb = new StringBuilder();
            AppendStructuredTextChildren(stEl, sb);
            return sb.ToString().Trim();
        }

        internal static void AppendStructuredTextChildren(XElement container, StringBuilder sb)
        {
            foreach (XElement node in container.Elements())
            {
                string tag = node.Name.LocalName;
                if (tag == "Token")
                {
                    sb.Append(node.Attribute("Text")?.Value);
                }
                else if (tag == "Blank")
                {
                    int count = 1;
                    if (int.TryParse(node.Attribute("Num")?.Value, out int n) && n > 0) count = n;
                    sb.Append(' ', count);
                }
                else if (tag == "NewLine")
                {
                    int count = 1;
                    if (int.TryParse(node.Attribute("Num")?.Value, out int n) && n > 0) count = n;
                    for (int i = 0; i < count; i++) sb.Append('\n');
                }
                else if (tag == "Access")
                {
                    string scope = node.Attribute("Scope")?.Value ?? string.Empty;
                    if (string.Equals(scope, "Call", StringComparison.OrdinalIgnoreCase))
                    {
                        AppendStructuredTextChildren(node, sb);
                    }
                    else
                    {
                        sb.Append(AccessFormatter.FormatAccessElement(node));
                    }
                }
                else if (tag == "Instruction")
                {
                    sb.Append(node.Attribute("Name")?.Value);
                    AppendStructuredTextChildren(node, sb);
                }
                else if (tag == "CallInfo")
                {
                    AppendCallInfo(node, sb);
                }
                else if (tag == "Instance")
                {
                    // Handled by parent CallInfo
                }
                else if (tag == "Parameter")
                {
                    sb.Append(node.Attribute("Name")?.Value);
                    AppendStructuredTextChildren(node, sb);
                }
                else if (tag == "NamelessParameter")
                {
                    AppendStructuredTextChildren(node, sb);
                }
                else if (tag == "LineComment")
                {
                    string text = node.Elements().FirstOrDefault(e => e.Name.LocalName == "Text")?.Value ?? node.Value;
                    sb.Append("//").Append(text);
                }
                else if (tag == "Comment")
                {
                    string text = node.Elements().FirstOrDefault(e => e.Name.LocalName == "Text")?.Value ?? node.Value;
                    sb.Append("(*").Append(text).Append("*)");
                }
                else if (node.HasElements)
                {
                    AppendStructuredTextChildren(node, sb);
                }
            }
        }

        private static void AppendCallInfo(XElement node, StringBuilder sb)
        {
            XElement inst = node.Elements().FirstOrDefault(e => e.Name.LocalName == "Instance");
            if (inst != null)
            {
                sb.Append(FormatInstanceElement(inst));
            }
            else
            {
                sb.Append(node.Attribute("Name")?.Value);
            }
            AppendStructuredTextChildren(node, sb);
        }

        private static string FormatInstanceElement(XElement inst)
        {
            string scope = inst.Attribute("Scope")?.Value ?? string.Empty;
            var comps = inst.Elements()
                .Where(e => e.Name.LocalName == "Component")
                .Select(AccessFormatter.FormatComponentElement)
                .Where(n => !string.IsNullOrEmpty(n));
            string name = string.Join(".", comps);
            return string.Equals(scope, "LocalVariable", StringComparison.OrdinalIgnoreCase) ? "#" + name : name;
        }
    }
}
