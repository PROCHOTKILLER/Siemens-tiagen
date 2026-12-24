using System.Collections.Generic;
using System.Linq;
using TiaGen.Core.Export;
using TiaGen.Core.Hmi;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class HmiXmlGeneratorTagAndTextListTests
    {
        [Fact]
        public void HmiXmlGenerator_Generates_Valid_TagTable_Xml_For_Internal_And_External_Tags()
        {
            var table = new HmiTagTableSpec
            {
                Name = "ProcessTags",
                Tags = new List<HmiTagSpec>
                {
                    new HmiTagSpec
                    {
                        Name = "UI_ScreenIndex",
                        DataType = "Int",
                        StartValue = "0",
                        Comment = new Dictionary<string, string> { ["en-US"] = "Active page index" }
                    },
                    new HmiTagSpec
                    {
                        Name = "PLC_MotorRun",
                        DataType = "Bool",
                        Connection = "HMI_Connection_1",
                        PlcTag = "DB_Process.MotorRun",
                        AcquisitionCycle = "500 ms",
                        AcquisitionMode = "CyclicContinuous"
                    }
                }
            };

            string xml = HmiXmlGenerator.GenerateTagTableXml(table, 17, new[] { "en-US", "pl-PL" });
            Assert.Contains("<Engineering version=\"V17\"", xml);
            Assert.Contains("<Hmi.Tag.TagTable ID=\"0\">", xml);
            Assert.Contains("<Name>ProcessTags</Name>", xml);
            Assert.Contains("<Name>UI_ScreenIndex</Name>", xml);
            Assert.Contains("<StartValue>0</StartValue>", xml);
            Assert.Contains("<DataType TargetID=\"@OpenLink\">", xml);
            Assert.Contains("<Name>PLC_MotorRun</Name>", xml);
            Assert.Contains("<Connection TargetID=\"@OpenLink\">", xml);
            Assert.Contains("<Name>HMI_Connection_1</Name>", xml);
            Assert.Contains("<ControllerTag TargetID=\"@OpenLink\">", xml);
            Assert.Contains("<Name>DB_Process.MotorRun</Name>", xml);
            Assert.Contains("<AcquisitionTriggerMode>Continuous</AcquisitionTriggerMode>", xml);

            // Round-trip through HmiMlAiSummarizer
            AiHmiTagTableSummary summary = HmiMlAiSummarizer.SummarizeTagTableXml(xml, "01_Process");
            Assert.Equal("ProcessTags", summary.Name);
            Assert.Equal(2, summary.Tags.Count);
            Assert.Equal("HMI_Connection_1", summary.Tags[1].Connection);
            Assert.Equal("DB_Process.MotorRun", summary.Tags[1].PlcTag);
        }

        [Theory]
        [InlineData("Bool", "Bool", "Binary", "1")]
        [InlineData("Int", "Int", "Binary", "2")]
        [InlineData("DInt", "DInt", "Binary", "4")]
        [InlineData("Real", "Real", "IEEE754Float", "4")]
        [InlineData("Byte", "USInt", "Binary", "1")]
        [InlineData("Word", "UInt", "Binary", "2")]
        [InlineData("Time", "DInt", "Binary", "4")]
        [InlineData("String", "WString", "Binary", "254")]
        [InlineData("Date_And_Time", "DateTime", "Binary", "8")]
        public void HmiXmlGenerator_Writes_Tag_Coding_Length_And_HmiDataType_Like_TiaPortal(
            string plcType, string hmiType, string coding, string length)
        {
            var table = new HmiTagTableSpec
            {
                Name = "Types",
                Tags = new List<HmiTagSpec>
                {
                    new HmiTagSpec { Name = "Internal", DataType = plcType },
                    new HmiTagSpec { Name = "External", DataType = plcType, Connection = "HMI_Connection_1", PlcTag = "DB_Plant.Value" }
                }
            };

            var tags = System.Xml.Linq.XDocument.Parse(HmiXmlGenerator.GenerateTagTableXml(table))
                .Descendants("Hmi.Tag.Tag").ToList();

            Assert.Equal(2, tags.Count);
            foreach (var tag in tags)
            {
                Assert.Equal(coding, tag.Element("AttributeList").Element("Coding").Value);
                Assert.Equal(length, tag.Element("AttributeList").Element("Length").Value);
                Assert.Equal(hmiType, tag.Element("LinkList").Element("HmiDataType").Element("Name").Value);
            }
            Assert.Equal(hmiType, tags[0].Element("LinkList").Element("DataType").Element("Name").Value);
            Assert.Equal(plcType, tags[1].Element("LinkList").Element("DataType").Element("Name").Value);
        }

        [Fact]
        public void HmiXmlGenerator_Writes_Absolute_Address_After_Length()
        {
            var table = new HmiTagTableSpec
            {
                Name = "Absolute",
                Tags = new List<HmiTagSpec>
                {
                    new HmiTagSpec { Name = "Level", DataType = "Real", Connection = "HMI_Connection_1", Address = "%MD100" }
                }
            };

            var attributes = System.Xml.Linq.XDocument.Parse(HmiXmlGenerator.GenerateTagTableXml(table))
                .Descendants("Hmi.Tag.Tag").Single().Element("AttributeList").Elements().Select(e => e.Name.LocalName);

            Assert.Equal(
                new[] { "AcquisitionTriggerMode", "AddressAccessMode", "Coding", "Length", "LogicalAddress", "Name" },
                attributes);
        }

        [Fact]
        public void HmiXmlGenerator_Generates_Valid_TextList_Xml_With_Xhtml_Entries()
        {
            var list = new HmiTextListSpec
            {
                Name = "MachineModes",
                ListRange = "Decimal",
                Comment = new Dictionary<string, string> { ["en-US"] = "Modes" },
                Entries = new List<HmiTextListEntrySpec>
                {
                    new HmiTextListEntrySpec { From = 0, DefaultEntry = true, Text = new Dictionary<string, string> { ["en-US"] = "Stop", ["pl-PL"] = "Stop" } },
                    new HmiTextListEntrySpec { From = 1, To = 5, Text = new Dictionary<string, string> { ["en-US"] = "Run", ["pl-PL"] = "Praca" } }
                }
            };

            string xml = HmiXmlGenerator.GenerateTextListXml(list, 17, new[] { "en-US", "pl-PL" });
            Assert.Contains("<Hmi.TextGraphicList.TextList ID=\"0\">", xml);
            Assert.Contains("<ListRange>Decimal</ListRange>", xml);
            Assert.Contains("<DefaultEntry>true</DefaultEntry>", xml);
            Assert.Contains("<EntryType>SingleValue</EntryType>", xml);
            Assert.Contains("<EntryType>Range</EntryType>", xml);
            Assert.Contains("<To>5</To>", xml);
            Assert.Contains("<body>", xml);
            Assert.Contains("<p>Run</p>", xml);

            // Verify XML is well-formed and has both entries
            var doc = System.Xml.Linq.XDocument.Parse(xml);
            Assert.Equal(2, doc.Descendants("Hmi.TextGraphicList.TextListEntry").Count());
        }
    }
}
