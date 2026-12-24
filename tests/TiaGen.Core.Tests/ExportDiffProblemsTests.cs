using System;
using System.IO;
using System.Linq;
using TiaGen.Core.Diff;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class ExportDiffProblemsTests : IDisposable
    {
        private const string OneTag =
            "{\"tagTables\":[{\"name\":\"IO\",\"tags\":[{\"name\":\"Start\",\"dataType\":\"Bool\",\"address\":\"%I0.0\"}]}]}";

        private readonly string _root = Path.Combine(Path.GetTempPath(), "tiagen-diff-problems-" + Guid.NewGuid().ToString("N"));
        private readonly string _a;
        private readonly string _b;

        public ExportDiffProblemsTests()
        {
            _a = Path.Combine(_root, "a");
            _b = Path.Combine(_root, "b");
            Directory.CreateDirectory(_a);
            Directory.CreateDirectory(_b);
        }

        public void Dispose()
        {
            try { Directory.Delete(_root, true); } catch { }
        }

        private static void Put(string dir, string rel, string content)
        {
            string path = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        }

        [Theory]
        [InlineData("hardware.json")]
        [InlineData("plc/PLC_1/plc-tags.json")]
        [InlineData("plc/PLC_1/blocks-summary.json")]
        [InlineData("plc/PLC_1/types-summary.json")]
        [InlineData("hmi/HMI_1/hmi-tags.json")]
        [InlineData("drives/G120_1/drive-params.json")]
        public void Malformed_Json_Is_A_Problem_Without_False_Removals(string rel)
        {
            string valid =
                "{\"devices\":[{\"name\":\"PLC_1\"}]," +
                "\"tagTables\":[{\"name\":\"IO\",\"tags\":[{\"name\":\"Start\"}]}]," +
                "\"blocks\":[{\"Name\":\"OB1\"}]," +
                "\"driveObjects\":[{\"name\":\"DO_1\",\"parameters\":[{\"name\":\"p1120\",\"value\":1}]}]}";
            Put(_a, rel, valid);
            Put(_b, rel, "{ not json");

            ExportDiffReport report = ExportDiffEngine.CompareDirectories(_a, _b);

            Assert.StartsWith($"target/{rel}: ", Assert.Single(report.Problems));
            Assert.False(report.HasDifferences);
        }

        [Theory]
        [InlineData("hardware.json", "{}")]
        [InlineData("plc/PLC_1/plc-tags.json", "{\"device\":\"PLC_1\"}")]
        [InlineData("plc/PLC_1/blocks-summary.json", "{\"blocks\":{}}")]
        [InlineData("hmi/HMI_1/hmi-tags.json", "[]")]
        [InlineData("drives/G120_1/drive-params.json", "42")]
        public void Missing_Expected_Array_Is_A_Problem(string rel, string content)
        {
            Put(_a, rel, content);
            Put(_b, rel, content);

            ExportDiffReport report = ExportDiffEngine.CompareDirectories(_a, _b);

            Assert.Equal(2, report.Problems.Count);
            Assert.StartsWith($"base/{rel}: ", report.Problems[0]);
            Assert.StartsWith($"target/{rel}: ", report.Problems[1]);
        }

        [Fact]
        public void Array_Root_Plc_Tags_File_Is_Compared()
        {
            Put(_a, "plc/PLC_1/plc-tags.json", "[{\"name\":\"IO\",\"tags\":[{\"name\":\"Start\",\"address\":\"%I0.0\"}]}]");
            Put(_b, "plc/PLC_1/plc-tags.json", "[{\"name\":\"IO\",\"tags\":[{\"name\":\"Start\",\"address\":\"%I0.1\"}]}]");

            ExportDiffReport report = ExportDiffEngine.CompareDirectories(_a, _b);

            Assert.Empty(report.Problems);
            DiffEntry change = Assert.Single(report.TagChanges);
            Assert.Equal(DiffChangeKind.Modified, change.Kind);
            Assert.Equal("IO/Start", change.Item);
        }

        [Fact]
        public void Missing_File_Is_Nothing_Exported_Without_Problem()
        {
            Put(_b, "plc/PLC_1/plc-tags.json", OneTag);

            ExportDiffReport report = ExportDiffEngine.CompareDirectories(_a, _b);

            Assert.Empty(report.Problems);
            Assert.Equal(DiffChangeKind.Added, Assert.Single(report.TagChanges).Kind);
        }

        [Fact]
        public void CamelCase_Hardware_Export_Is_Compared()
        {
            Put(_a, "hardware.json", "{\"devices\":[{\"name\":\"PLC_1\",\"role\":\"PLC\",\"ip\":\"192.168.0.1\"}]}");
            Put(_b, "hardware.json", "{\"devices\":[{\"name\":\"PLC_1\",\"role\":\"PLC\",\"ip\":\"192.168.0.2\"}]}");

            ExportDiffReport report = ExportDiffEngine.CompareDirectories(_a, _b);

            Assert.Empty(report.Problems);
            Assert.Contains("192.168.0.2", Assert.Single(report.DeviceChanges).Details);
        }

        [Fact]
        public void Renderers_Print_Problems_First_And_Never_Claim_No_Differences()
        {
            Put(_a, "plc/PLC_1/plc-tags.json", OneTag);
            Put(_b, "plc/PLC_1/plc-tags.json", "{ not json");

            ExportDiffReport report = ExportDiffEngine.CompareDirectories(_a, _b);

            foreach (string text in new[] { ExportDiffEngine.RenderMarkdown(report), ExportDiffEngine.RenderConsole(report) })
            {
                Assert.DoesNotContain("No differences detected", text);
                Assert.Contains("No differences found in the files that could be read", text);
                Assert.Contains(report.Problems.Single(), text);
                Assert.True(text.IndexOf("Could not compare", StringComparison.Ordinal) < text.IndexOf("Base", StringComparison.Ordinal));
            }
        }
    }
}
