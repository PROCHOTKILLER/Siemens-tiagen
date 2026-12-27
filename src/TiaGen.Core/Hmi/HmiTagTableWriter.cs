using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using TiaGen.Core.Manifest;
using TiaGen.Core.Resources;
using static TiaGen.Core.Hmi.HmiTagTypeMapper;
using static TiaGen.Core.Hmi.HmiTextElements;

namespace TiaGen.Core.Hmi
{
    /// <summary>Writes a Hmi.Tag.TagTable document.</summary>
    internal static class HmiTagTableWriter
    {
        public static string Write(
            HmiTagTableSpec table,
            int tiaMajorVersion,
            IEnumerable<string> languages)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (string.IsNullOrWhiteSpace(table.Name))
                throw new ArgumentException(CoreText.Hmi_TagTableNameRequired, nameof(table));

            var langs = (languages ?? new[] { "en-US", "pl-PL" })
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (langs.Count == 0) langs.Add("en-US");

            int nextId = 0;
            Func<string> allocId = () => (nextId++).ToString("X", CultureInfo.InvariantCulture);

            string tableId = allocId(); // "0"
            var objList = new XElement("ObjectList");

            foreach (var tag in table.Tags ?? new List<HmiTagSpec>())
            {
                objList.Add(BuildTag(tag, langs, allocId));
            }

            var tableEl = new XElement("Hmi.Tag.TagTable",
                new XAttribute("ID", tableId),
                new XElement("AttributeList",
                    new XElement("Name", table.Name)),
                objList);

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("Document",
                    new XElement("Engineering", new XAttribute("version", $"V{tiaMajorVersion}")),
                    tableEl));

            var sb = new StringBuilder();
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true,
                IndentChars = "  ",
                NewLineChars = "\n",
                OmitXmlDeclaration = false
            };
            using (var writer = XmlWriter.Create(sb, settings))
            {
                doc.Save(writer);
            }

            return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"") + "\n";
        }

        private static XElement BuildTag(HmiTagSpec tag, List<string> langs, Func<string> allocId)
        {
            string tagId = allocId();
            bool isExternal = !string.IsNullOrWhiteSpace(tag.Connection);
            string dataType = string.IsNullOrWhiteSpace(tag.DataType) ? "Bool" : tag.DataType.Trim();
            string triggerMode = MapAcquisitionTriggerMode(tag.AcquisitionMode);

            var attrList = new XElement("AttributeList");
            attrList.Add(new XElement("AcquisitionTriggerMode", triggerMode));

            bool hasAbsolute = isExternal && string.IsNullOrWhiteSpace(tag.PlcTag) && !string.IsNullOrWhiteSpace(tag.Address);
            if (isExternal)
            {
                attrList.Add(new XElement("AddressAccessMode", hasAbsolute ? "Absolute" : "Symbolic"));
            }

            // [WARNINGS AND CONSEQUENCES] TIA Portal assumes Binary when Coding is missing and then rejects floating-point tags.
            attrList.Add(new XElement("Coding", ResolveTagCoding(dataType)));

            int? length = ResolveTagByteLength(dataType, tag.Length);
            if (length.HasValue)
            {
                attrList.Add(new XElement("Length", length.Value.ToString(CultureInfo.InvariantCulture)));
            }

            if (hasAbsolute)
            {
                attrList.Add(new XElement("LogicalAddress", tag.Address.Trim()));
            }

            attrList.Add(new XElement("Name", tag.Name));

            if (!string.IsNullOrWhiteSpace(tag.StartValue))
            {
                attrList.Add(new XElement("StartValue", tag.StartValue));
            }

            var linkList = new XElement("LinkList");
            string acqCycle = string.IsNullOrWhiteSpace(tag.AcquisitionCycle) ? "1 s" : tag.AcquisitionCycle.Trim();
            linkList.Add(new XElement("AcquisitionCycle",
                new XAttribute("TargetID", "@OpenLink"),
                new XElement("Name", acqCycle)));

            if (isExternal)
            {
                linkList.Add(new XElement("Connection",
                    new XAttribute("TargetID", "@OpenLink"),
                    new XElement("Name", tag.Connection.Trim())));

                if (!string.IsNullOrWhiteSpace(tag.PlcTag))
                {
                    linkList.Add(new XElement("ControllerTag",
                        new XAttribute("TargetID", "@OpenLink"),
                        new XElement("Name", tag.PlcTag.Trim())));
                }
            }

            // [INTENT AND RATIONALE] DataType is the PLC type; an internal tag has no PLC side, so both links name the HMI type.
            string hmiDataType = MapHmiDataType(dataType);
            linkList.Add(new XElement("DataType",
                new XAttribute("TargetID", "@OpenLink"),
                new XElement("Name", isExternal ? dataType : hmiDataType)));

            linkList.Add(new XElement("HmiDataType",
                new XAttribute("TargetID", "@OpenLink"),
                new XElement("Name", hmiDataType)));

            var tagEl = new XElement("Hmi.Tag.Tag",
                new XAttribute("ID", tagId),
                new XAttribute("CompositionName", "Tags"),
                attrList,
                linkList);

            if (tag.Comment != null && tag.Comment.Count > 0)
            {
                tagEl.Add(new XElement("ObjectList",
                    BuildMultilingualText("Comment", tag.Comment, langs, allocId)));
            }

            return tagEl;
        }
    }
}
