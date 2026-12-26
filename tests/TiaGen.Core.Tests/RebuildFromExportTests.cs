using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Apply;
using TiaGen.Core.Export;
using TiaGen.Core.Hardware;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>Manifest features used to rebuild a project from its export.</summary>
    public sealed class RebuildFromExportTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "tiagen-rebuild-" + Guid.NewGuid().ToString("N"));

        public RebuildFromExportTests() => Directory.CreateDirectory(_dir);

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); }
            catch (IOException) { }
        }

        [Fact]
        public void XmlDb_Ranks_Between_Udt_And_Other_Sources_And_Before_Ob()
        {
            var manifest = Manifest();
            manifest.Plc = new PlcOptions
            {
                TargetDevice = "PLC_1",
                Sources = new List<ExternalSourceSpec>
                {
                    new ExternalSourceSpec { Kind = "Scl", File = Write("Main.scl", "") },
                    new ExternalSourceSpec { Kind = "XmlDb", File = Write("Data.xml", "<Document />"), AfterTechnologyObjects = true },
                    new ExternalSourceSpec { Kind = "Udt", File = Write("Type.udt", "") }
                }
            };

            PlanOutcome outcome = Plan(manifest);

            Assert.False(outcome.HasErrors);
            List<ResolvedSourceItem> sources = outcome.Plan.ResolvedSources;
            Assert.Equal(new[] { "Udt", "XmlDb", "Scl" }, sources.Select(s => s.Kind).ToArray());
            Assert.True(sources[1].AfterTechnologyObjects);
            Assert.False(sources[0].AfterTechnologyObjects);
            Assert.True(SourceKinds.IsDataBlockImport("xmldb"));
            Assert.True(SourceKinds.IsBlockImport("XmlDb"));
            Assert.False(SourceKinds.IsLad(sources[1]));
        }

        [Theory]
        [InlineData("Data.scl")]
        [InlineData("Data.lad.json")]
        public void XmlDb_Requires_An_Xml_File(string fileName)
        {
            var manifest = Manifest();
            manifest.Plc = new PlcOptions
            {
                TargetDevice = "PLC_1",
                Sources = new List<ExternalSourceSpec> { new ExternalSourceSpec { Kind = "XmlDb", File = Write(fileName, "{}") } }
            };

            PlanOutcome outcome = Plan(manifest);

            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_SRC_EXT");
        }

        [Fact]
        public void TagTableImports_Are_Resolved_And_Validated()
        {
            string table = Write("Tags.xml", "<Document><SW.Tags.PlcTagTable ID=\"0\" /></Document>");
            var manifest = Manifest();
            manifest.Plc = new PlcOptions
            {
                TargetDevice = "PLC_1",
                TagTableImports = new List<TagTableImportSpec> { new TagTableImportSpec { File = table, TargetGroup = "Line" } }
            };

            PlanOutcome ok = Plan(manifest);

            Assert.False(ok.HasErrors);
            ResolvedTagTableImport import = Assert.Single(Assert.Single(ok.Plan.ResolvedPlcs).ResolvedTagTableImports);
            Assert.Equal(Path.GetFullPath(table), import.AbsolutePath);
            Assert.Equal("Line", import.TargetGroup);

            manifest.Plc.TagTableImports.Add(new TagTableImportSpec { File = table });
            manifest.Plc.TagTableImports.Add(new TagTableImportSpec { File = Path.Combine(_dir, "missing.xml") });
            manifest.Plc.TagTableImports.Add(new TagTableImportSpec { File = Write("Tags.txt", "x") });
            manifest.Plc.TagTableImports.Add(new TagTableImportSpec { File = Write("Block.xml", "<Document />") });
            manifest.Plc.TagTableImports.Add(new TagTableImportSpec());

            PlanOutcome bad = Plan(manifest);

            foreach (string code in new[] { "DUPLICATE", "MISSING", "EXT", "CONTENT", "FILE" })
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_TAGIMPORT_" + code);
        }

        [Fact]
        public void ItemSettings_Load_From_Export_Without_Excluded_Attributes()
        {
            string export = Write("hardware.json", @"{
  ""devices"": [
    { ""name"": ""Other"", ""items"": [ { ""name"": ""X"", ""attributes"": { ""A"": 1 } } ] },
    { ""name"": ""ET_1"", ""items"": [
      { ""name"": ""Rail"", ""path"": ""Rail"" },
      { ""name"": ""AI 4x_1"", ""path"": ""Rail/AI 4x_1"",
        ""attributes"": { ""InterferenceSuppression"": ""Hz50"", ""Name"": ""n"", ""StartAddress"": 4, ""PnDeviceName"": ""x"", ""WebPassword"": ""x"" },
        ""channels"": [
          { ""number"": 0, ""type"": ""Analog"", ""ioType"": ""Input"", ""attributes"": { ""Smoothing"": 4, ""Comment"": ""c"" } },
          { ""type"": ""Analog"", ""attributes"": { ""Smoothing"": 4 } }
        ] }
    ] }
  ]
}");
            var manifest = Manifest(new DeviceSpec
            {
                Name = "PLC_1",
                TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                ItemSettingsFile = export,
                ItemSettingsDevice = "ET_1"
            });

            PlanOutcome outcome = Plan(manifest);

            Assert.False(outcome.HasErrors);
            ResolvedDeviceSettings settings = Assert.Single(outcome.Plan.ResolvedDeviceSettings);
            ItemSettingsSpec item = Assert.Single(settings.FileItems);
            Assert.Equal("Rail/AI 4x_1", item.Item);
            Assert.Equal(new[] { "InterferenceSuppression" }, item.Attributes.Keys);
            ChannelSettingsSpec channel = Assert.Single(item.Channels);
            Assert.Equal(0, channel.Number);
            Assert.Equal(new[] { "Smoothing" }, channel.Attributes.Keys);
        }

        [Fact]
        public void ItemSettings_Reports_Invalid_Entries()
        {
            var device = new DeviceSpec
            {
                Name = "PLC_1",
                TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                ItemSettings = new List<ItemSettingsSpec>
                {
                    new ItemSettingsSpec { Attributes = new Dictionary<string, object> { ["A"] = 1L } },
                    new ItemSettingsSpec { Item = "M1", Attributes = new Dictionary<string, object> { ["AccessPassword"] = "x" } },
                    new ItemSettingsSpec { Item = "M2", Attributes = new Dictionary<string, object> { ["A"] = null } },
                    new ItemSettingsSpec { Item = "M3", Channels = new List<ChannelSettingsSpec> { new ChannelSettingsSpec() } }
                },
                ItemSettingsFile = Path.Combine(_dir, "missing.json")
            };

            PlanOutcome outcome = Plan(Manifest(device));

            foreach (string code in new[] { "ITEM", "SECRET", "VALUE", "CHANNEL", "FILE" })
                Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HW_SETTINGS_" + code);
        }

        [Fact]
        public void HardwareItemMatcher_Matches_By_Path_Or_Name()
        {
            var paths = new List<string> { "Rail", "Rail/Module", "Rail/Module/Port", "Other/Module" };

            Assert.Equal(new[] { 1 }, HardwareItemMatcher.FindItems(paths, "Rail/Module", false));
            Assert.Equal(new[] { 2 }, HardwareItemMatcher.FindItems(paths, "Port", false));
            Assert.Equal(new[] { 1, 3 }, HardwareItemMatcher.FindItems(paths, "Module", false));
            Assert.Equal(new[] { 0 }, HardwareItemMatcher.FindItems(paths, "Rail", true));
            Assert.Empty(HardwareItemMatcher.FindItems(paths, "Missing", false));

            var spec = new ChannelSettingsSpec { Number = 1, IoType = "input" };
            Assert.True(HardwareItemMatcher.ChannelMatches(spec, 1, "Analog", "Input"));
            Assert.False(HardwareItemMatcher.ChannelMatches(spec, 2, "Analog", "Input"));
            Assert.False(HardwareItemMatcher.ChannelMatches(spec, 1, "Analog", "Output"));
        }

        [Fact]
        public void AttributeValues_Are_Converted_To_The_Attribute_Type()
        {
            Assert.True(AttributeValueConverter.TryConvert(5L, typeof(int), out object number, out _));
            Assert.Equal(5, Assert.IsType<int>(number));
            Assert.True(AttributeValueConverter.TryConvert("monday", typeof(DayOfWeek), out object day, out _));
            Assert.Equal(DayOfWeek.Monday, day);
            Assert.False(AttributeValueConverter.TryConvert("Noday", typeof(DayOfWeek), out _, out string error));
            Assert.False(string.IsNullOrEmpty(error));
            Assert.False(AttributeValueConverter.TryConvert(300L, typeof(byte), out _, out _));
        }

        [Fact]
        public void MultiPass_Retries_Until_Dependencies_Are_Met()
        {
            var done = new HashSet<int>();

            var failed = MultiPass.Run(new[] { 3, 2, 1, 9 }, item =>
            {
                if (item == 1 || done.Contains(item - 1))
                {
                    done.Add(item);
                    return null;
                }
                return "waits";
            });

            Assert.Equal(9, Assert.Single(failed).Key);
            Assert.Equal(3, done.Count);
        }

        [Fact]
        public void Drive_Parameters_Are_Validated()
        {
            var device = new DeviceSpec
            {
                Name = "PLC_1",
                TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                Drive = new DriveSpec
                {
                    Telegram = new DriveTelegramSpec { Number = 1, StartAddressIn = 256, StartAddressOut = 256 },
                    Parameters = new List<DriveParameterSpec>
                    {
                        new DriveParameterSpec { Name = "p1120[0]", Value = 2.5 },
                        new DriveParameterSpec { Name = "p1121", Value = 3L }
                    }
                }
            };

            Assert.False(Plan(Manifest(device)).HasErrors);

            device.Drive.Telegram.Number = 0;
            device.Drive.Telegram.StartAddressIn = -1;
            device.Drive.Parameters.Add(new DriveParameterSpec { Name = "r0002", Value = 1L });
            device.Drive.Parameters.Add(new DriveParameterSpec { Name = "p1121", Value = 4L });
            device.Drive.Parameters.Add(new DriveParameterSpec { Name = "p1135" });

            PlanOutcome bad = Plan(Manifest(device));

            foreach (string code in new[] { "TELEGRAM", "ADDRESS", "PARAM_NAME", "PARAM_DUP", "PARAM_VALUE" })
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_DRIVE_" + code);
        }

        [Fact]
        public void GraphicsDirectory_Takes_Sorted_Xml_Files_Only()
        {
            string graphics = Path.Combine(_dir, "graphics");
            Directory.CreateDirectory(Path.Combine(graphics, "sub"));
            var manifest = Manifest();
            manifest.Project.GraphicsDirectory = graphics;

            Assert.Contains(Plan(manifest).Diagnostics, d => d.Code == "PLAN_GRAPHICS_EMPTY");

            foreach (string name in new[] { "b.xml", "a.xml", "a.png", Path.Combine("sub", "c.xml") })
                File.WriteAllText(Path.Combine(graphics, name), "<Document />");
            PlanOutcome ok = Plan(manifest);

            Assert.False(ok.HasErrors);
            Assert.Equal(new[] { "a.xml", "b.xml" }, ok.Plan.GraphicsFiles.Select(Path.GetFileName));

            manifest.Project.GraphicsDirectory = Path.Combine(_dir, "nowhere");
            Assert.Contains(Plan(manifest).Diagnostics, d => d.Code == "PLAN_GRAPHICS_MISSING");
        }

        [Fact]
        public void Graphics_Is_An_Export_Scope()
        {
            var request = new ExportRequest();
            ExportScopes.Enable(request, new[] { "graphics" });

            Assert.True(request.ExportGraphics);
            Assert.False(request.ExportHmiScreens);
        }

        private ProjectManifest Manifest(DeviceSpec device = null) => new ProjectManifest
        {
            Project = new ProjectOptions { Name = "Rebuild", TargetDirectory = _dir },
            Hardware = new HardwareOptions
            {
                Devices = new List<DeviceSpec>
                {
                    device ?? new DeviceSpec { Name = "PLC_1", TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9" }
                }
            }
        };

        private PlanOutcome Plan(ProjectManifest manifest) => new ProjectPlanner().CreatePlan(manifest, _dir);

        private string Write(string name, string content)
        {
            string path = Path.Combine(_dir, name);
            File.WriteAllText(path, content);
            return path;
        }
    }
}
