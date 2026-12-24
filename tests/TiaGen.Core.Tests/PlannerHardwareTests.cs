using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class PlannerHardwareTests
    {
        [Fact]
        public void Planner_Validates_Profinet_IoSystems_Success_And_Errors()
        {
            var manifest = new ProjectManifest
            {
                Project = new ProjectOptions { Name = "PN_Line", TargetDirectory = "out" },
                Hardware = new HardwareOptions
                {
                    Subnets = new List<SubnetSpec> { new SubnetSpec { Name = "PN_IE_1" } },
                    Devices = new List<DeviceSpec>
                    {
                        new DeviceSpec { Name = "PLC_1", TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9", Ip = new IpConfigSpec { Subnet = "PN_IE_1", Address = "192.168.0.1" } },
                        new DeviceSpec { Name = "ET200SP_1", TypeIdentifier = "OrderNumber:6ES7 155-6AU01-0BN0/V4.2", Ip = new IpConfigSpec { Subnet = "PN_IE_1", Address = "192.168.0.10" } }
                    },
                    IoSystems = new List<IoSystemSpec>
                    {
                        new IoSystemSpec
                        {
                            Name = "PROFINET IO-System",
                            Subnet = "PN_IE_1",
                            ControllerDevice = "PLC_1",
                            IoDevices = new List<IoDeviceLinkSpec>
                            {
                                new IoDeviceLinkSpec { Device = "ET200SP_1", PnDeviceName = "et200sp-1", DeviceNumber = 1 }
                            }
                        }
                    }
                }
            };

            var planner = new ProjectPlanner();
            PlanOutcome ok = planner.CreatePlan(manifest, Environment.CurrentDirectory);
            Assert.False(ok.HasErrors);

            // Break controller ref, self-reference and deviceNumber out of range
            manifest.Hardware.IoSystems[0].IoDevices.Add(new IoDeviceLinkSpec { Device = "PLC_1", DeviceNumber = 70000 });
            manifest.Hardware.IoSystems[0].IoDevices.Add(new IoDeviceLinkSpec { Device = "UnknownVfd" });
            PlanOutcome bad = planner.CreatePlan(manifest, Environment.CurrentDirectory);
            Assert.True(bad.HasErrors);
            Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HW_IOSYS_SELF");
            Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HW_IOSYS_DEVNUM");
            Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HW_IOSYS_DEV_REF");
        }

        [Theory]
        [InlineData("ReadOnly", "Skip", "PLAN_HW_SEC_LEVEL")]
        [InlineData("FullAccess", "Protected", "PLAN_HW_MASTER_SECRET_MODE")]
        [InlineData("HMIAccess", "Skip", "PLAN_HW_SEC_PWD")]
        [InlineData("fullaccess", "skip", null)]
        public void Planner_Rejects_Unknown_Security_Settings(string accessLevel, string masterSecretMode, string expectedCode)
        {
            var manifest = new ProjectManifest
            {
                Project = new ProjectOptions { Name = "Line", TargetDirectory = "out" },
                Hardware = new HardwareOptions
                {
                    Devices = new List<DeviceSpec>
                    {
                        new DeviceSpec
                        {
                            Name = "PLC_1",
                            TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                            Security = new DeviceSecuritySpec { AccessLevel = accessLevel, MasterSecretMode = masterSecretMode }
                        }
                    }
                }
            };

            PlanOutcome outcome = new ProjectPlanner().CreatePlan(manifest, Environment.CurrentDirectory);

            if (expectedCode == null)
                Assert.False(outcome.HasErrors);
            else
                Assert.Contains(outcome.Diagnostics, d => d.Code == expectedCode);
        }

        [Fact]
        public void Planner_Validates_Aml_Hardware_Strategy_And_Options()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-aml-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string amlPath = Path.Combine(tmpDir, "station.aml");
            File.WriteAllText(amlPath, "<CAEXFile />");

            try
            {
                var manifest = new ProjectManifest
                {
                    Project = new ProjectOptions { Name = "AmlProject", TargetDirectory = tmpDir },
                    Hardware = new HardwareOptions
                    {
                        Strategy = "Aml",
                        AmlImportFile = amlPath,
                        AmlImportOptions = "OverwriteTiaDevice"
                    },
                    Plc = new PlcOptions { TargetDevice = "PLC_From_Aml" }
                };

                var planner = new ProjectPlanner();
                PlanOutcome ok = planner.CreatePlan(manifest, tmpDir);
                Assert.False(ok.HasErrors);
                Assert.Equal(Path.GetFullPath(amlPath), ok.Plan.AmlImportFileAbsolute);

                manifest.Hardware.AmlImportOptions = "InvalidOption";
                PlanOutcome badOpt = planner.CreatePlan(manifest, tmpDir);
                Assert.True(badOpt.HasErrors);
                Assert.Contains(badOpt.Diagnostics, d => d.Code == "PLAN_HW_AML_OPTION");

                manifest.Hardware.AmlImportFile = null;
                PlanOutcome missingAml = planner.CreatePlan(manifest, tmpDir);
                Assert.True(missingAml.HasErrors);
                Assert.Contains(missingAml.Diagnostics, d => d.Code == "PLAN_HW_AML_REQUIRED");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void Planner_Validates_DeviceGroup_Path_Syntax()
        {
            var manifest = new ProjectManifest
            {
                Project = new ProjectOptions { Name = "BadGroupDemo", TargetDirectory = "out" },
                Hardware = new HardwareOptions
                {
                    Devices = new List<DeviceSpec>
                    {
                        new DeviceSpec
                        {
                            Name = "PLC_1",
                            Group = "Line1/999InvalidLeadingDigit",
                            TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9"
                        }
                    }
                }
            };

            var planner = new ProjectPlanner();
            PlanOutcome bad = planner.CreatePlan(manifest, Environment.CurrentDirectory);
            Assert.True(bad.HasErrors);
            Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HW_DEV_GROUP");
        }

        [Fact]
        public void Planner_Allows_SignalBoard_On_Cpu_Slot_Same_Number_As_Rack_Slot()
        {
            var manifest = new ProjectManifest
            {
                Tia = new TiaOptions { MajorVersion = 17 },
                Project = new ProjectOptions { Name = "S71200SignalBoardDemo", TargetDirectory = "out" },
                Hardware = new HardwareOptions
                {
                    Devices = new List<DeviceSpec>
                    {
                        new DeviceSpec
                        {
                            Name = "PLC_1215",
                            TypeIdentifier = "OrderNumber:6ES7 215-1AG40-0XB0/V4.5",
                            Modules = new List<ModuleSpec>
                            {
                                new ModuleSpec { Parent = "Rack", Slot = 3, Name = "DI8_DQ8", TypeIdentifier = "OrderNumber:6ES7 223-1BH32-0XB0/V2.0", StartAddressIn = 12, ByteLengthIn = 1, StartAddressOut = 12, ByteLengthOut = 1 },
                                new ModuleSpec { Parent = "Cpu", Slot = 3, Name = "SB_AQ1", TypeIdentifier = "OrderNumber:6ES7 232-4HA30-0XB0/V1.0", StartAddressOut = 80, ByteLengthOut = 2 }
                            }
                        }
                    }
                }
            };

            PlanOutcome outcome = new ProjectPlanner().CreatePlan(manifest, Environment.CurrentDirectory);
            Assert.False(outcome.HasErrors);
        }
    }
}
