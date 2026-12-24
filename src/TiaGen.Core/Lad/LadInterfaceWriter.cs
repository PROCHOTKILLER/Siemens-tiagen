using System;
using System.Collections.Generic;
using System.Xml.Linq;
using static TiaGen.Core.Lad.LadXmlNamespaces;

namespace TiaGen.Core.Lad
{
    /// <summary>Writes the SW/Interface/v5 sections of a block.</summary>
    internal static class LadInterfaceWriter
    {
        public static XElement BuildInterfaceSections(LadBlockSpec spec, List<string> langs)
        {
            var sections = new XElement(NsInterface + "Sections");
            var iface = spec.Interface ?? new LadInterfaceSpec();

            if (string.Equals(spec.BlockType, "OB", StringComparison.OrdinalIgnoreCase))
            {
                string secType = spec.SecondaryType ?? "ProgramCycle";
                var inputSec = new XElement(NsInterface + "Section", new XAttribute("Name", "Input"));
                if (string.Equals(secType, "ProgramCycle", StringComparison.OrdinalIgnoreCase))
                {
                    inputSec.Add(BuildInformativeMember("Initial_Call", "Bool", "Initial call of this OB"));
                    inputSec.Add(BuildInformativeMember("Remanence", "Bool", "=True, if remanent data are available"));
                }
                else if (string.Equals(secType, "CyclicInterrupt", StringComparison.OrdinalIgnoreCase))
                {
                    inputSec.Add(BuildInformativeMember("Initial_Call", "Bool", "Initial call of this OB"));
                    inputSec.Add(BuildInformativeMember("Event_Count", "Int", "Events discarded"));
                }
                else if (string.Equals(secType, "Startup", StringComparison.OrdinalIgnoreCase))
                {
                    inputSec.Add(BuildInformativeMember("LostRetentive", "Bool", "True if retentive data are lost"));
                    inputSec.Add(BuildInformativeMember("LostRTC", "Bool", "True if date and time are lost"));
                }
                sections.Add(inputSec);
                sections.Add(BuildSection("Temp", iface.Temp));
                sections.Add(BuildSection("Constant", iface.Constant));
                return sections;
            }

            sections.Add(BuildSection("Input", iface.Input));
            sections.Add(BuildSection("Output", iface.Output));
            sections.Add(BuildSection("InOut", iface.InOut));

            if (string.Equals(spec.BlockType, "FB", StringComparison.OrdinalIgnoreCase))
            {
                sections.Add(BuildSection("Static", iface.Static));
            }

            sections.Add(BuildSection("Temp", iface.Temp));
            sections.Add(BuildSection("Constant", iface.Constant));

            if (string.Equals(spec.BlockType, "FC", StringComparison.OrdinalIgnoreCase))
            {
                string retType = string.IsNullOrWhiteSpace(spec.ReturnType) ? "Void" : LadDatatypes.NormalizeDatatype(spec.ReturnType);
                sections.Add(new XElement(NsInterface + "Section",
                    new XAttribute("Name", "Return"),
                    new XElement(NsInterface + "Member",
                        new XAttribute("Name", "Ret_Val"),
                        new XAttribute("Datatype", retType))));
            }

            return sections;
        }

        private static XElement BuildInformativeMember(string name, string dataType, string commentEn)
        {
            return new XElement(NsInterface + "Member",
                new XAttribute("Name", name),
                new XAttribute("Datatype", dataType),
                new XAttribute("Accessibility", "Public"),
                new XAttribute("Informative", "true"),
                new XElement(NsInterface + "Comment",
                    new XElement(NsInterface + "MultiLanguageText",
                        new XAttribute("Lang", "en-US"),
                        commentEn)));
        }

        private static XElement BuildSection(string name, List<LadMemberSpec> members)
        {
            var sec = new XElement(NsInterface + "Section", new XAttribute("Name", name));
            foreach (var m in members ?? new List<LadMemberSpec>())
            {
                string dt = LadDatatypes.NormalizeDatatype(m.DataType);
                var el = new XElement(NsInterface + "Member",
                    new XAttribute("Name", m.Name),
                    new XAttribute("Datatype", dt));

                if (!string.IsNullOrWhiteSpace(m.Version))
                {
                    el.Add(new XAttribute("Version", m.Version));
                }
                else if (LadDatatypes.VersionedSystemTypes.Contains(m.DataType))
                {
                    el.Add(new XAttribute("Version", "1.0"));
                    el.Add(new XAttribute("Remanence", "NonRetain"));
                }

                if (!string.IsNullOrWhiteSpace(m.StartValue))
                {
                    el.Add(new XElement(NsInterface + "StartValue", m.StartValue));
                }

                if (m.Comment != null && m.Comment.Count > 0)
                {
                    var cmt = new XElement(NsInterface + "Comment");
                    foreach (var kv in m.Comment)
                    {
                        cmt.Add(new XElement(NsInterface + "MultiLanguageText",
                            new XAttribute("Lang", kv.Key),
                            kv.Value ?? string.Empty));
                    }
                    el.Add(cmt);
                }

                sec.Add(el);
            }
            return sec;
        }
    }
}
