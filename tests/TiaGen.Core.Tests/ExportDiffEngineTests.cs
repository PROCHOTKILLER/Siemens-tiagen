using System;
using System.IO;
using System.Linq;
using TiaGen.Core.Diff;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class ExportDiffEngineTests
    {
        [Fact]
        public void DiffEngine_Returns_NoDifferences_When_Only_Volatile_Metadata_Changes()
        {
            string root = Path.Combine(Path.GetTempPath(), "tiagen-diff-same-" + Guid.NewGuid().ToString("N"));
            string dirA = Path.Combine(root, "a");
            string dirB = Path.Combine(root, "b");
            Directory.CreateDirectory(Path.Combine(dirA, "plc", "PLC_1", "blocks"));
            Directory.CreateDirectory(Path.Combine(dirB, "plc", "PLC_1", "blocks"));

            try
            {
                File.WriteAllText(Path.Combine(dirA, "index.json"), "{\"ProjectName\":\"Demo\",\"ExportedAtUtc\":\"2026-01-01T00:00:00Z\"}");
                File.WriteAllText(Path.Combine(dirB, "index.json"), "{\"ProjectName\":\"Demo\",\"ExportedAtUtc\":\"2026-12-22T20:00:00Z\"}");
                File.WriteAllText(Path.Combine(dirA, "hardware.json"), "{\"Devices\":[{\"Name\":\"PLC_1\",\"Role\":\"PLC\",\"Ip\":\"192.168.0.1\"}]}");
                File.WriteAllText(Path.Combine(dirB, "hardware.json"), "{\"Devices\":[{\"Name\":\"PLC_1\",\"Role\":\"PLC\",\"Ip\":\"192.168.0.1\"}]}");
                File.WriteAllText(Path.Combine(dirA, "plc", "PLC_1", "blocks", "Main.scl"), "BEGIN\n  \"Out\" := \"In\";\nEND_ORGANIZATION_BLOCK\n");
                File.WriteAllText(Path.Combine(dirB, "plc", "PLC_1", "blocks", "Main.scl"), "BEGIN\r\n  \"Out\" := \"In\";\r\nEND_ORGANIZATION_BLOCK\r\n");

                ExportDiffReport report = ExportDiffEngine.CompareDirectories(dirA, dirB);
                Assert.False(report.HasDifferences);
                Assert.Equal(0, report.Overall.Total);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        [Fact]
        public void DiffEngine_Detects_Hardware_Tag_Block_Hmi_And_Drive_Changes_And_Renders_Markdown()
        {
            string root = Path.Combine(Path.GetTempPath(), "tiagen-diff-chg-" + Guid.NewGuid().ToString("N"));
            string dirA = Path.Combine(root, "a");
            string dirB = Path.Combine(root, "b");
            Directory.CreateDirectory(Path.Combine(dirA, "plc", "PLC_1", "blocks"));
            Directory.CreateDirectory(Path.Combine(dirB, "plc", "PLC_1", "blocks"));
            Directory.CreateDirectory(Path.Combine(dirA, "hmi", "HMI_1"));
            Directory.CreateDirectory(Path.Combine(dirB, "hmi", "HMI_1"));
            Directory.CreateDirectory(Path.Combine(dirA, "vfd", "G120_1"));
            Directory.CreateDirectory(Path.Combine(dirB, "vfd", "G120_1"));

            try
            {
                File.WriteAllText(Path.Combine(dirA, "hardware.json"), "{\"Devices\":[{\"Name\":\"PLC_1\",\"Role\":\"PLC\",\"Ip\":\"192.168.0.1\"}]}");
                File.WriteAllText(Path.Combine(dirB, "hardware.json"), "{\"Devices\":[{\"Name\":\"PLC_1\",\"Role\":\"PLC\",\"Ip\":\"192.168.0.2\"},{\"Name\":\"PLC_2\",\"Role\":\"PLC\",\"Ip\":\"192.168.0.3\"}]}");

                File.WriteAllText(Path.Combine(dirA, "plc", "PLC_1", "tags.json"), "{\"tagTables\":[{\"Name\":\"IO\",\"Tags\":[{\"Name\":\"Start\",\"DataType\":\"Bool\",\"Address\":\"%I0.0\"}]}]}");
                File.WriteAllText(Path.Combine(dirB, "plc", "PLC_1", "tags.json"), "{\"tagTables\":[{\"Name\":\"IO\",\"Tags\":[{\"Name\":\"Start\",\"DataType\":\"Bool\",\"Address\":\"%I0.1\"},{\"Name\":\"Stop\",\"DataType\":\"Bool\",\"Address\":\"%I0.2\"}]}]}");

                File.WriteAllText(Path.Combine(dirA, "plc", "PLC_1", "blocks", "FB_Motor.scl"), "IF #Start THEN\n  #Run := TRUE;\nEND_IF;\n");
                File.WriteAllText(Path.Combine(dirB, "plc", "PLC_1", "blocks", "FB_Motor.scl"), "IF #Start AND NOT #Stop THEN\n  #Run := TRUE;\nEND_IF;\n");
                File.WriteAllText(Path.Combine(dirB, "plc", "PLC_1", "blocks", "FB_New.scl"), "// new block\n");

                File.WriteAllText(Path.Combine(dirA, "hmi", "HMI_1", "hmi-tags.json"), "{\"tagTables\":[{\"Name\":\"T1\",\"Tags\":[{\"Name\":\"UI_Mode\",\"DataType\":\"Int\",\"Connection\":\"internal\"}]}]}");
                File.WriteAllText(Path.Combine(dirB, "hmi", "HMI_1", "hmi-tags.json"), "{\"tagTables\":[{\"Name\":\"T1\",\"Tags\":[{\"Name\":\"UI_Mode\",\"DataType\":\"DInt\",\"Connection\":\"internal\"}]}]}");

                File.WriteAllText(Path.Combine(dirA, "vfd", "G120_1", "drive-params.json"), "{\"driveObjects\":[{\"Name\":\"DO_1\",\"Parameters\":[{\"Name\":\"p1120\",\"Value\":\"5.0\",\"Unit\":\"s\"}]}]}");
                File.WriteAllText(Path.Combine(dirB, "vfd", "G120_1", "drive-params.json"), "{\"driveObjects\":[{\"Name\":\"DO_1\",\"Parameters\":[{\"Name\":\"p1120\",\"Value\":\"10.0\",\"Unit\":\"s\"}]}]}");

                ExportDiffReport report = ExportDiffEngine.CompareDirectories(dirA, dirB);
                Assert.True(report.HasDifferences);
                Assert.Equal(2, report.DeviceChanges.Count);
                Assert.Equal(3, report.TagChanges.Count);
                Assert.Single(report.DriveParamChanges);
                Assert.Equal(2, report.FileChanges.Count);

                var fbDiff = report.FileChanges.Single(f => f.Item == "FB_Motor");
                Assert.Contains(fbDiff.UnifiedDiff, l => l.StartsWith("- IF #Start THEN"));
                Assert.Contains(fbDiff.UnifiedDiff, l => l.StartsWith("+ IF #Start AND NOT #Stop THEN"));

                string md = ExportDiffEngine.RenderMarkdown(report);
                Assert.Contains("# TiaGen Export Diff Report", md);
                Assert.Contains("p1120", md);
                Assert.Contains("FB_Motor.scl", md);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        [Fact]
        public void DiffEngine_Performs_PerBlock_Semantic_Diff_On_BlocksSummary_And_PlcTags()
        {
            string root = Path.Combine(Path.GetTempPath(), "tiagen-diff-blk-" + Guid.NewGuid().ToString("N"));
            string dirA = Path.Combine(root, "a");
            string dirB = Path.Combine(root, "b");
            Directory.CreateDirectory(Path.Combine(dirA, "plc", "PLC_Master"));
            Directory.CreateDirectory(Path.Combine(dirB, "plc", "PLC_Master"));

            try
            {
                File.WriteAllText(Path.Combine(dirA, "plc", "PLC_Master", "blocks-summary.json"),
                    "{\"blocks\":[{\"Name\":\"OB1\",\"Language\":\"LAD\"},{\"Name\":\"DB_MasterDemo\",\"Interface\":[{\"Name\":\"Offset\",\"DataType\":\"Real\"}]}]}");
                File.WriteAllText(Path.Combine(dirB, "plc", "PLC_Master", "blocks-summary.json"),
                    "{\"blocks\":[{\"Name\":\"OB1\",\"Language\":\"LAD\"},{\"Name\":\"DB_MasterDemo\",\"Interface\":[{\"Name\":\"Offset\",\"DataType\":\"Real\",\"StartValue\":\"2.5\"}]},{\"Name\":\"FB_Added\",\"Language\":\"SCL\"}]}");

                File.WriteAllText(Path.Combine(dirA, "plc", "PLC_Master", "plc-tags.json"),
                    "{\"tagTables\":[{\"Name\":\"Master_IO\",\"Tags\":[{\"Name\":\"Line_Start\",\"DataType\":\"Bool\",\"Address\":\"%I0.0\"}]}]}");
                File.WriteAllText(Path.Combine(dirB, "plc", "PLC_Master", "plc-tags.json"),
                    "{\"tagTables\":[{\"Name\":\"Master_IO\",\"Tags\":[{\"Name\":\"Line_Start\",\"DataType\":\"Bool\",\"Address\":\"%I0.0\"},{\"Name\":\"Line_Pause\",\"DataType\":\"Bool\",\"Address\":\"%I0.1\"}]}]}");

                ExportDiffReport report = ExportDiffEngine.CompareDirectories(dirA, dirB);
                Assert.True(report.HasDifferences);
                Assert.Single(report.TagChanges);
                Assert.Equal("PlcTags", report.TagChanges[0].Category);
                Assert.Equal("Master_IO/Line_Pause", report.TagChanges[0].Item);

                Assert.Equal(2, report.FileChanges.Count);
                Assert.Contains(report.FileChanges, f => f.Category == "PlcBlocks" && f.Item == "DB_MasterDemo" && f.Kind == DiffChangeKind.Modified);
                Assert.Contains(report.FileChanges, f => f.Category == "PlcBlocks" && f.Item == "FB_Added" && f.Kind == DiffChangeKind.Added);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }
    }
}
