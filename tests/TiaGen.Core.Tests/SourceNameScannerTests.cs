using System;
using System.IO;
using System.Text;
using TiaGen.Core.Apply;
using TiaGen.Core.IO;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>The Safety and Know-How guards see only the names found here.</summary>
    public sealed class SourceNameScannerTests : IDisposable
    {
        private readonly TempDirectory _temp = new TempDirectory("tests");

        public void Dispose() => _temp.Dispose();

        [Fact]
        public void Scl_File_With_Several_Definitions_Reports_All_Of_Them()
        {
            SourceNames names = Scan("a.scl",
                "FUNCTION_BLOCK \"F_Guard // main\"\nEND_FUNCTION_BLOCK\n" +
                "function FC 10 : Void\nEND_FUNCTION\n" +
                "TYPE \"UDT_Drive\"\nEND_TYPE\nDATA_BLOCK DB_Plant\nEND_DATA_BLOCK");

            Assert.Equal(new[] { "F_Guard // main", "FC10", "DB_Plant" }, names.Blocks);
            Assert.Equal(new[] { "UDT_Drive" }, names.Types);
        }

        [Fact]
        public void Definitions_In_Comments_And_Strings_Are_Ignored()
        {
            SourceNames names = Scan("a.scl",
                "(* see FUNCTION_BLOCK \"Old\" *) // FUNCTION \"Older\"\n" +
                "FUNCTION_BLOCK \"New\"\n#text := 'DATA_BLOCK DB_Fake';\nEND_FUNCTION_BLOCK");

            Assert.Equal(new[] { "New" }, names.Blocks);
            Assert.Empty(names.Types);
        }

        [Fact]
        public void Unbalanced_Comment_Mark_In_A_Title_Does_Not_Hide_A_Block()
        {
            SourceNames names = Scan("a.scl",
                "FUNCTION \"FC_A\" : Void\nTITLE = level (* 2\nEND_FUNCTION\nFUNCTION_BLOCK \"F_Stop\"\nEND_FUNCTION_BLOCK (* end *)");

            Assert.Contains("F_Stop", names.Blocks);
        }

        [Fact]
        public void Xml_Export_Reports_Blocks_And_Types()
        {
            SourceNames names = Scan("a.xml",
                "<Document><Engineering version=\"V17\" />" +
                "<SW.Blocks.FB ID=\"0\"><AttributeList><Name>F_Guard</Name></AttributeList></SW.Blocks.FB>" +
                "<SW.Types.PlcStruct ID=\"1\"><AttributeList><Name>UDT_Drive</Name></AttributeList></SW.Types.PlcStruct></Document>");

            Assert.Equal(new[] { "F_Guard" }, names.Blocks);
            Assert.Equal(new[] { "UDT_Drive" }, names.Types);
        }

        [Theory]
        [InlineData("a.xml", "<Document><SW.Blocks.FB ID=\"0\"><AttributeList/></SW.Blocks.FB></Document>", "has no Name")]
        [InlineData("a.xml", "<Document>", "is not valid XML")]
        [InlineData("a.xml", "<Document/>", "No block or type definition")]
        [InlineData("a.scl", "// empty", "No block or type definition")]
        public void Unreadable_Files_Are_Errors_Not_Empty_Results(string name, string content, string expected)
        {
            Assert.Contains(expected, Assert.Throws<InvalidDataException>(() => Scan(name, content)).Message);
        }

        [Fact]
        public void Xml_With_A_Dtd_Is_Rejected()
        {
            Assert.Throws<InvalidDataException>(() => Scan("a.xml",
                "<!DOCTYPE d [<!ENTITY e SYSTEM \"file:///c:/x\">]><Document>&e;</Document>"));
        }

        private SourceNames Scan(string name, string content)
        {
            string path = Path.Combine(_temp.FullPath, name);
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return SourceNameScanner.Scan(path);
        }
    }
}
