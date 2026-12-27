using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Diff;
using TiaGen.Core.Json;
using TiaGen.Core.Reporting;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>JSON output uses camelCase, and exports written in PascalCase by older versions stay readable.</summary>
    public sealed class JsonNamingTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "tiagen-naming-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        [Fact]
        public void Every_Property_Is_CamelCase_At_Every_Level()
        {
            var report = new ExportDiffReport();
            report.FileChanges.Add(new DiffFileEntry { Category = "PlcBlocks", Item = "Main", Kind = DiffChangeKind.Modified });
            var result = new ToolResult { Ok = true, Command = "diff" };
            result.Data["diff"] = report;

            JObject json = JObject.Parse(result.ToJson());

            string[] pascal = json.Descendants().OfType<JProperty>().Select(p => p.Name)
                .Where(name => char.IsUpper(name[0])).ToArray();
            Assert.Empty(pascal);
            Assert.Equal("Modified", (string)json["data"]["diff"]["fileChanges"][0]["kind"]);
        }

        [Fact]
        public void Dictionary_Keys_Keep_The_Names_From_Tia_Portal()
        {
            var attributes = new Dictionary<string, object> { ["OverwriteDeviceNames"] = true, ["Static"] = 1 };

            JObject json = JObject.Parse(ReportJson.Serialize(attributes));

            Assert.Equal(new[] { "OverwriteDeviceNames", "Static" }, json.Properties().Select(p => p.Name));
        }

        [Theory]
        [InlineData("hardware.json",
            "{\"Devices\":[{\"Name\":\"PLC_1\",\"Role\":\"PLC\",\"Ip\":\"192.168.0.1\"}]}",
            "{\"devices\":[{\"name\":\"PLC_1\",\"role\":\"PLC\",\"ip\":\"192.168.0.1\"}]}")]
        [InlineData("plc/PLC_1/blocks-summary.json",
            "{\"blocks\":[{\"Name\":\"Main\",\"Rungs\":[{\"Logic\":\"A\"}],\"Interface\":{\"Static\":[{\"Name\":\"X\",\"DataType\":\"Real\"}]}}]}",
            "{\"blocks\":[{\"name\":\"Main\",\"rungs\":[{\"logic\":\"A\"}],\"interface\":{\"Static\":[{\"name\":\"X\",\"dataType\":\"Real\"}]}}]}")]
        [InlineData("plc/PLC_1/plc-tags.json",
            "{\"tagTables\":[{\"Name\":\"IO\",\"Tags\":[{\"Name\":\"Start\",\"DataType\":\"Bool\",\"Address\":\"%I0.0\"}],\"Constants\":[{\"Name\":\"C\",\"DataType\":\"Int\",\"Value\":\"5\"}]}]}",
            "{\"tagTables\":[{\"name\":\"IO\",\"tags\":[{\"name\":\"Start\",\"dataType\":\"Bool\",\"address\":\"%I0.0\"}],\"constants\":[{\"name\":\"C\",\"dataType\":\"Int\",\"value\":\"5\"}]}]}")]
        [InlineData("hmi/HMI_1/hmi-tags.json",
            "{\"tagTables\":[{\"Name\":\"T\",\"Tags\":[{\"Name\":\"Mode\",\"DataType\":\"Int\",\"Connection\":\"C1\",\"PlcTag\":\"DB.Mode\"}]}]}",
            "{\"tagTables\":[{\"name\":\"T\",\"tags\":[{\"name\":\"Mode\",\"dataType\":\"Int\",\"connection\":\"C1\",\"plcTag\":\"DB.Mode\"}]}]}")]
        [InlineData("hmi/HMI_1/hmi-screens.json",
            "{\"screens\":[{\"Name\":\"S1\",\"ReferencedTags\":[\"Mode\"],\"Events\":[]}]}",
            "{\"screens\":[{\"name\":\"S1\",\"referencedTags\":[\"Mode\"],\"events\":[]}]}")]
        [InlineData("drives/G120_1/drive-params.json",
            "{\"driveObjects\":[{\"Name\":\"DO_1\",\"Parameters\":[{\"Name\":\"p1120\",\"Value\":\"5.0\",\"Unit\":\"s\"}]}]}",
            "{\"driveObjects\":[{\"name\":\"DO_1\",\"parameters\":[{\"name\":\"p1120\",\"value\":\"5.0\",\"unit\":\"s\"}]}]}")]
        public void Export_From_An_Older_Version_Equals_The_Same_Export_In_CamelCase(string file, string older, string newer)
        {
            ExportDiffReport same = Compare(file, older, newer);

            Assert.Empty(same.Problems);
            Assert.False(same.HasDifferences);
        }

        [Fact]
        public void Change_Between_An_Older_And_A_Newer_Export_Is_Found()
        {
            ExportDiffReport report = Compare("plc/PLC_1/plc-tags.json",
                "{\"tagTables\":[{\"Name\":\"IO\",\"Tags\":[{\"Name\":\"Start\",\"DataType\":\"Bool\",\"Address\":\"%I0.0\"}]}]}",
                "{\"tagTables\":[{\"name\":\"IO\",\"tags\":[{\"name\":\"Start\",\"dataType\":\"Bool\",\"address\":\"%I0.1\"}]}]}");

            DiffEntry change = Assert.Single(report.TagChanges);
            Assert.Equal("IO/Start", change.Item);
            Assert.Equal(DiffChangeKind.Modified, change.Kind);
        }

        [Theory]
        [InlineData("{\"Value\":1,\"value\":2}", "{\"Value\":3,\"value\":2}")]
        [InlineData("{\"value\":2,\"Value\":1}", "{\"value\":2,\"Value\":3}")]
        [InlineData("{\"IPAddress\":1,\"IpAddress\":2}", "{\"IPAddress\":1,\"IpAddress\":3}")]
        public void Names_That_Differ_Only_In_Case_Do_Not_Hide_A_Change(string before, string after)
        {
            ExportDiffReport report = Compare("hardware.json", Device(before), Device(after));

            Assert.Equal("PLC_1", Assert.Single(report.DeviceChanges).Item);
        }

        private static string Device(string attributes) =>
            "{\"devices\":[{\"name\":\"PLC_1\",\"attributes\":" + attributes + "}]}";

        private ExportDiffReport Compare(string file, string before, string after)
        {
            return ExportDiffEngine.CompareDirectories(WriteExport("a", file, before), WriteExport("b", file, after));
        }

        private string WriteExport(string name, string file, string json)
        {
            string directory = Path.Combine(_root, name);
            string path = Path.Combine(directory, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json);
            return directory;
        }
    }
}
