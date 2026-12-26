using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using TiaGen.Core.IO;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>Free numbers for exported blocks whose old number is taken in the target project.</summary>
    public sealed class BlockNumberRegistryTests : IDisposable
    {
        private readonly TempDirectory _sources = new TempDirectory("numbers-src");
        private readonly TempDirectory _copies = new TempDirectory("numbers-copy");
        private readonly List<DiagnosticIssue> _warnings = new List<DiagnosticIssue>();

        public void Dispose()
        {
            _sources.Dispose();
            _copies.Dispose();
        }

        [Fact]
        public void Conflict_With_A_Technology_Object_Gives_The_Next_Free_Number()
        {
            string file = Block("GlobalDB", "DB_Control", 2);
            var numbers = new BlockNumberRegistry();
            numbers.Add("DB", "DB_Plant", 1);
            numbers.Add("DB", "PID_Zone", 2);

            string prepared = numbers.PrepareImport(file, _copies, _warnings);

            Assert.NotEqual(file, prepared);
            Assert.Equal("3", NumberIn(prepared));
            Assert.Equal("2", NumberIn(file));
            DiagnosticIssue warning = Assert.Single(_warnings);
            Assert.Equal("BLOCK_RENUMBERED", warning.Code);
            Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
            Assert.Contains("'DB_Control' is imported as DB3: DB2 from the file belongs to 'PID_Zone'", warning.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void A_Copy_Differs_Only_In_The_Number()
        {
            string file = Block("GlobalDB", "DB_Control", 2);
            var numbers = new BlockNumberRegistry();
            numbers.Add("DB", "Other", 2);

            string prepared = File.ReadAllText(numbers.PrepareImport(file, _copies, _warnings));

            string expected = File.ReadAllText(file).Replace("<Number>2</Number>", "<Number>1</Number>", StringComparison.Ordinal);
            Assert.Equal(expected.ReplaceLineEndings(), prepared.ReplaceLineEndings());
        }

        [Theory]
        [InlineData("GlobalDB", "DB_Control", "true", "FB", "Other")]     // another kind has its own numbers
        [InlineData("GlobalDB", "DB_Control", "true", "DB", "db_control")] // the block itself, being replaced
        [InlineData("GlobalDB", "DB_Control", "false", "DB", "Other")]    // a fixed number is the user's decision
        [InlineData("OB", "Startup", "true", "OB", "Other")]              // the number of an OB belongs to its event
        public void The_File_Is_Used_As_It_Is(string element, string name, string autoNumber, string usedKind, string usedName)
        {
            string file = Block(element, name, 5, autoNumber);
            var numbers = new BlockNumberRegistry();
            numbers.Add(usedKind, usedName, 5);

            Assert.Equal(file, numbers.PrepareImport(file, _copies, _warnings));
            Assert.Empty(_warnings);
        }

        [Theory]
        [InlineData("FB", "FB")]
        [InlineData("FC", "FC")]
        [InlineData("InstanceDB", "DB")]
        public void Automatic_Numbering_Is_Assumed_Without_The_Attribute(string element, string kind)
        {
            string file = Block(element, "Block", 1, autoNumber: null);
            var numbers = new BlockNumberRegistry();
            numbers.Add(kind, "Other", 1);

            Assert.Equal("2", NumberIn(numbers.PrepareImport(file, _copies, _warnings)));
        }

        [Fact]
        public void A_Replaced_Block_Keeps_The_Number_It_Has_In_The_Project()
        {
            string file = Block("GlobalDB", "DB_Control", 2);
            var numbers = new BlockNumberRegistry();
            numbers.Add("DB", "Other", 2);
            numbers.Add("DB", "DB_Control", 7);

            Assert.Equal("7", NumberIn(numbers.PrepareImport(file, _copies, _warnings)));
        }

        [Fact]
        public void Numbers_Named_In_The_Plan_Are_Not_Given_Away()
        {
            string first = Block("GlobalDB", "DB_First", 1);
            var plan = new ResolvedPlcPlan
            {
                Options = new PlcOptions
                {
                    InstanceDbs = new List<InstanceDbSpec> { new InstanceDbSpec { Name = "DB_Inst", AutoNumber = false, Number = 3 } }
                },
                ResolvedSources = new List<ResolvedSourceItem>
                {
                    new ResolvedSourceItem { Kind = "XmlDb", AbsolutePath = first },
                    new ResolvedSourceItem { Kind = "XmlDb", AbsolutePath = Block("GlobalDB", "DB_Second", 2) },
                    new ResolvedSourceItem { Kind = "Scl", AbsolutePath = "not-read.scl" }
                },
                ResolvedTechnologyObjects = new List<ResolvedTechnologyObjectSpec>
                {
                    new ResolvedTechnologyObjectSpec
                    {
                        Spec = new TechnologyObjectSpec { Name = "PID_1" },
                        ImportXmlAbsolute = Block("TechnologicalInstanceDB", "PID_1", 4, prefix: "SW.TechnologicalObjects.")
                    },
                    new ResolvedTechnologyObjectSpec { Spec = new TechnologyObjectSpec { Name = "PID_2", AutoNumber = false, Number = 5 } }
                }
            };
            BlockNumberRegistry numbers = BlockNumberRegistry.ForPlan(plan);
            numbers.Add("DB", "Existing", 1);

            Assert.Equal("6", NumberIn(numbers.PrepareImport(first, _copies, _warnings)));
        }

        [Fact]
        public void Two_Files_With_The_Same_Number_Get_Different_Numbers()
        {
            string first = Block("GlobalDB", "DB_First", 1);
            string second = Block("GlobalDB", "DB_Second", 1);
            var numbers = new BlockNumberRegistry();

            Assert.Equal(first, numbers.PrepareImport(first, _copies, _warnings));
            numbers.Add("DB", "DB_First", 1);

            Assert.Equal("2", NumberIn(numbers.PrepareImport(second, _copies, _warnings)));
        }

        [Theory]
        [InlineData("<Document>")]
        [InlineData("<Document />")]
        public void A_File_Without_A_Readable_Block_Is_Left_To_Tia_Portal(string content)
        {
            string file = _sources.WriteXml("broken", content);
            var plan = new ResolvedPlcPlan { ResolvedSources = { new ResolvedSourceItem { Kind = "XmlDb", AbsolutePath = file } } };
            BlockNumberRegistry numbers = BlockNumberRegistry.ForPlan(plan);
            numbers.Add("DB", "Other", 1);

            Assert.Equal(file, numbers.PrepareImport(file, _copies, _warnings));
            Assert.Empty(_warnings);
        }

        private string Block(string element, string name, int number, string autoNumber = "true", string prefix = "SW.Blocks.")
        {
            string auto = autoNumber == null ? "" : $"<AutoNumber>{autoNumber}</AutoNumber>\r\n      ";
            return _sources.WriteXml(name,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                $"<Document>\r\n  <Engineering version=\"V17\" />\r\n  <{prefix}{element} ID=\"0\">\r\n    <AttributeList>\r\n      {auto}" +
                "<Interface><Sections xmlns=\"http://www.siemens.com/automation/Openness/SW/Interface/v5\"><Section Name=\"Static\" /></Sections></Interface>\r\n      " +
                $"<Name>{name}</Name>\r\n      <Number>{number}</Number>\r\n    </AttributeList>\r\n    " +
                $"<ObjectList><Text> </Text></ObjectList>\r\n  </{prefix}{element}>\r\n</Document>");
        }

        private static string NumberIn(string file)
        {
            foreach (XElement number in XDocument.Load(file).Descendants("Number")) return number.Value;
            return null;
        }
    }
}
