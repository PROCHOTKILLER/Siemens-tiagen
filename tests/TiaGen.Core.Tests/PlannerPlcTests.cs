using System;
using System.Collections.Generic;
using System.IO;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class PlannerPlcTests
    {
        [Fact]
        public void Planner_Validates_TechnologyObjects_Success_And_Errors()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-to-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string xmlPath = Path.Combine(tmpDir, "PID_Saved.xml");
            File.WriteAllText(xmlPath, "<Document />");

            try
            {
                var manifest = new ProjectManifest
                {
                    Project = new ProjectOptions { Name = "ToDemo", TargetDirectory = tmpDir },
                    Hardware = new HardwareOptions
                    {
                        Devices = new List<DeviceSpec>
                        {
                            new DeviceSpec { Name = "PLC_1", TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9" }
                        }
                    },
                    Plc = new PlcOptions
                    {
                        TargetDevice = "PLC_1",
                        TechnologyObjects = new List<TechnologyObjectSpec>
                        {
                            new TechnologyObjectSpec
                            {
                                Name = "PID_Zone1",
                                Type = "PID_Compact",
                                Version = "2.4",
                                Parameters = new Dictionary<string, object> { ["Retain.CtrlParams.Gain"] = 2.5 }
                            },
                            new TechnologyObjectSpec
                            {
                                Name = "PID_Zone2",
                                ImportXml = xmlPath,
                                IfExists = "Skip"
                            }
                        }
                    }
                };

                var planner = new ProjectPlanner();
                PlanOutcome ok = planner.CreatePlan(manifest, tmpDir);
                Assert.False(ok.HasErrors);
                Assert.Equal(2, ok.Plan.ResolvedTechnologyObjects.Count);
                Assert.Equal(Path.GetFullPath(xmlPath), ok.Plan.ResolvedTechnologyObjects[1].ImportXmlAbsolute);

                // Trigger validation errors
                manifest.Plc.TechnologyObjects.Add(new TechnologyObjectSpec { Name = "PID_Zone1", Type = "PID_Compact", Version = "not-a-ver" });
                manifest.Plc.TechnologyObjects.Add(new TechnologyObjectSpec { Name = "TO_NoSource", AutoNumber = false, Number = 0, IfExists = "BadPolicy" });
                PlanOutcome bad = planner.CreatePlan(manifest, tmpDir);
                Assert.True(bad.HasErrors);
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_PLC_TO_DUP");
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_PLC_TO_VERSION");
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_PLC_TO_SOURCE");
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_PLC_TO_NUMBER");
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_PLC_TO_IFEXISTS");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void Planner_Supports_MultiPlc_With_DeviceGroups_And_PerPlc_TagNamespaces()
        {
            var manifest = new ProjectManifest
            {
                Project = new ProjectOptions { Name = "MultiPlcLine", TargetDirectory = "out" },
                Hardware = new HardwareOptions
                {
                    Subnets = new List<SubnetSpec> { new SubnetSpec { Name = "PN/IE_1" } },
                    Devices = new List<DeviceSpec>
                    {
                        new DeviceSpec
                        {
                            Name = "PLC_Master",
                            Group = "Line1/Controllers",
                            TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                            Ip = new IpConfigSpec { Subnet = "PN/IE_1", Address = "192.168.30.10" }
                        },
                        new DeviceSpec
                        {
                            Name = "PLC_Slave",
                            Group = "Line1/Controllers",
                            TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                            Ip = new IpConfigSpec { Subnet = "PN/IE_1", Address = "192.168.30.11" }
                        }
                    }
                },
                Plcs = new List<PlcOptions>
                {
                    new PlcOptions
                    {
                        TargetDevice = "PLC_Master",
                        TagTables = new List<TagTableSpec>
                        {
                            new TagTableSpec
                            {
                                Name = "IO",
                                Tags = new List<TagSpec> { new TagSpec { Name = "EStop_OK", DataType = "Bool", Address = "%I0.0" } }
                            }
                        }
                    },
                    new PlcOptions
                    {
                        TargetDevice = "PLC_Slave",
                        TagTables = new List<TagTableSpec>
                        {
                            new TagTableSpec
                            {
                                Name = "IO",
                                // Same tag name is allowed on a different PLC
                                Tags = new List<TagSpec> { new TagSpec { Name = "EStop_OK", DataType = "Bool", Address = "%I0.0" } }
                            }
                        }
                    }
                }
            };

            var planner = new ProjectPlanner();
            PlanOutcome ok = planner.CreatePlan(manifest, Environment.CurrentDirectory);
            Assert.False(ok.HasErrors);
            Assert.Equal(2, ok.Plan.ResolvedPlcs.Count);
            Assert.Equal("PLC_Master", ok.Plan.ResolvedPlcs[0].TargetDevice);
            Assert.Equal("PLC_Slave", ok.Plan.ResolvedPlcs[1].TargetDevice);

            // Duplicate PLC target across legacy $.plc and $.plcs[] must fail
            manifest.Plc = new PlcOptions { TargetDevice = "PLC_Master" };
            PlanOutcome dup = planner.CreatePlan(manifest, Environment.CurrentDirectory);
            Assert.True(dup.HasErrors);
            Assert.Contains(dup.Diagnostics, d => d.Code == "PLAN_PLC_DUP_TARGET");
        }

        [Fact]
        public void Planner_Allows_TechnologyObject_Update_Without_Creation_Source_And_Al20_Libraries()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-v100-plan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string lib20 = Path.Combine(tmpDir, "StdLib.al20");
            File.WriteAllText(lib20, "stub");

            try
            {
                var manifest = new ProjectManifest
                {
                    Tia = new TiaOptions { MajorVersion = 20 },
                    Project = new ProjectOptions { Name = "V20Line", TargetDirectory = tmpDir },
                    Libraries = new List<LibraryReference>
                    {
                        new LibraryReference { Alias = "Std20", Path = lib20 }
                    },
                    Hardware = new HardwareOptions
                    {
                        Devices = new List<DeviceSpec>
                        {
                            new DeviceSpec { Name = "PLC_1", TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9" }
                        }
                    },
                    Plc = new PlcOptions
                    {
                        TargetDevice = "PLC_1",
                        TechnologyObjects = new List<TechnologyObjectSpec>
                        {
                            new TechnologyObjectSpec
                            {
                                Name = "PID_Zone1",
                                IfExists = "Update",
                                Parameters = new Dictionary<string, object> { ["Retain.CtrlParams.Gain"] = 2.5 }
                            }
                        }
                    }
                };

                PlanOutcome outcome = new ProjectPlanner().CreatePlan(manifest, tmpDir);
                Assert.False(outcome.HasErrors);
                Assert.EndsWith(".ap20", outcome.Plan.ExpectedProjectFileAbsolute);
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }
    }
}
