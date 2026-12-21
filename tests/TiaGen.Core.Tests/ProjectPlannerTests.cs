using System;
using System.IO;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class ProjectPlannerTests
    {
        [Fact]
        public void Rejects_Tia_Version_Below_17()
        {
            var manifest = CreateMinimalManifest();
            manifest.Tia.MajorVersion = 16;

            var outcome = new ProjectPlanner().CreatePlan(manifest, Path.GetTempPath());

            Assert.True(outcome.HasErrors);
            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_TIA_VERSION");
        }

        [Fact]
        public void Detects_Slot_Conflict_And_Io_Address_Overlap()
        {
            var manifest = CreateMinimalManifest();
            manifest.Hardware.Devices[0].Modules.Add(new ModuleSpec
            {
                Slot = 2, Name = "DI_1", TypeIdentifier = "OrderNumber:6ES7 521-1BH10-0AA0/V1.0",
                StartAddressIn = 0, ByteLengthIn = 2
            });
            manifest.Hardware.Devices[0].Modules.Add(new ModuleSpec
            {
                Slot = 2, Name = "DI_2", TypeIdentifier = "OrderNumber:6ES7 521-1BH10-0AA0/V1.0",
                StartAddressIn = 1, ByteLengthIn = 2
            });

            var outcome = new ProjectPlanner().CreatePlan(manifest, Path.GetTempPath());

            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HW_SLOT_CONFLICT");
            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HW_IO_OVERLAP");
        }

        [Fact]
        public void Orders_Udt_Before_Scl_Before_Ob_Sources()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "tiagen-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                File.WriteAllText(Path.Combine(tempDir, "Main.scl"), "// ob");
                File.WriteAllText(Path.Combine(tempDir, "FB_Pump.scl"), "// fb");
                File.WriteAllText(Path.Combine(tempDir, "UDT_Pump.udt"), "// udt");

                var manifest = CreateMinimalManifest();
                manifest.Plc.Sources.Add(new ExternalSourceSpec { Kind = "Ob", File = "Main.scl" });
                manifest.Plc.Sources.Add(new ExternalSourceSpec { Kind = "Scl", File = "FB_Pump.scl" });
                manifest.Plc.Sources.Add(new ExternalSourceSpec { Kind = "Udt", File = "UDT_Pump.udt" });

                var outcome = new ProjectPlanner().CreatePlan(manifest, tempDir);

                Assert.False(outcome.HasErrors);
                Assert.Equal(3, outcome.Plan.ResolvedSources.Count);
                Assert.Equal("UDT_Pump.udt", outcome.Plan.ResolvedSources[0].SourceName);
                Assert.Equal("FB_Pump.scl", outcome.Plan.ResolvedSources[1].SourceName);
                Assert.Equal("Main.scl", outcome.Plan.ResolvedSources[2].SourceName);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void Validates_V17_Device_Security_Passwords()
        {
            var manifest = CreateMinimalManifest();
            manifest.Hardware.Devices[0].Security = new DeviceSecuritySpec
            {
                AccessLevel = "ReadAccess",
                FullAccessPassword = "",
                MasterSecretMode = "Protect",
                MasterSecretPassword = ""
            };

            var outcome = new ProjectPlanner().CreatePlan(manifest, Path.GetTempPath());

            Assert.True(outcome.HasErrors);
            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HW_SEC_PWD");
            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HW_MASTER_SECRET_PWD");
        }

        [Fact]
        public void ManifestLoader_Replaces_Default_Language_List_Without_Duplicates()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "tiagen-lang-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(tempFile, @"{
  ""schemaVersion"": ""1.0"",
  ""project"": {
    ""name"": ""LangTest"",
    ""targetDirectory"": ""C:\\TiaBuilds"",
    ""languages"": { ""active"": [""en-US"", ""pl-PL""] }
  }
}");
            try
            {
                var manifest = ManifestLoader.LoadFromFile(tempFile, out _);
                Assert.Equal(2, manifest.Project.Languages.Active.Count);
                Assert.Equal("en-US", manifest.Project.Languages.Active[0]);
                Assert.Equal("pl-PL", manifest.Project.Languages.Active[1]);
            }
            finally
            {
                File.Delete(tempFile);
            }
        }

        private static ProjectManifest CreateMinimalManifest()
        {
            return new ProjectManifest
            {
                Tia = new TiaOptions { MajorVersion = 17 },
                Project = new ProjectOptions
                {
                    Name = "TestProject",
                    TargetDirectory = @"D:\TiaBuilds"
                },
                Hardware = new HardwareOptions
                {
                    Subnets = { new SubnetSpec { Name = "PN_IE_1" } },
                    Devices =
                    {
                        new DeviceSpec
                        {
                            Name = "PLC_Station_1",
                            ItemName = "PLC_1",
                            TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                            Ip = new IpConfigSpec { Subnet = "PN_IE_1", Address = "192.168.0.10" },
                            Security = new DeviceSecuritySpec
                            {
                                AccessLevel = "FullAccess",
                                MasterSecretMode = "Protect",
                                MasterSecretPassword = "TiaGen#2026!"
                            }
                        }
                    }
                },
                Plc = new PlcOptions { TargetDevice = "PLC_Station_1" }
            };
        }
    }
}
