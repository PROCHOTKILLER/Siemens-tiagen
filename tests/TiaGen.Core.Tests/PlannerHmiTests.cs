using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class PlannerHmiTests
    {
        [Fact]
        public void Planner_Validates_And_Orders_Hmi_Configurations()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-hmi-plan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string connXml = Path.Combine(tmpDir, "conn.xml");
            string scrXml = Path.Combine(tmpDir, "screen.xml");
            string tblXml = Path.Combine(tmpDir, "tags.xml");
            File.WriteAllText(connXml, "<Document />");
            File.WriteAllText(scrXml, "<Document />");
            File.WriteAllText(tblXml, "<Document />");

            try
            {
                var manifest = new ProjectManifest
                {
                    Project = new ProjectOptions { Name = "HmiLine", TargetDirectory = tmpDir },
                    Hardware = new HardwareOptions
                    {
                        Devices = new List<DeviceSpec>
                        {
                            new DeviceSpec { Name = "HMI_1", Group = "Line1/HMI", TypeIdentifier = "OrderNumber:6AV2 124-0GC01-0AX0/17.0.0.0" }
                        }
                    },
                    Hmis = new List<HmiOptions>
                    {
                        new HmiOptions
                        {
                            TargetDevice = "HMI_1",
                            XmlImports = new List<HmiXmlImportSpec>
                            {
                                new HmiXmlImportSpec { Kind = "Screen", File = scrXml, TargetFolder = "01_Main" },
                                new HmiXmlImportSpec { Kind = "TagTable", File = tblXml },
                                new HmiXmlImportSpec { Kind = "Connection", File = connXml }
                            },
                            TagTables = new List<HmiTagTableSpec>
                            {
                                new HmiTagTableSpec
                                {
                                    Name = "InternalTags",
                                    Tags = new List<HmiTagSpec>
                                    {
                                        new HmiTagSpec { Name = "UI_SelectedPage", DataType = "Int", StartValue = "1" }
                                    }
                                }
                            }
                        }
                    }
                };

                var planner = new ProjectPlanner();
                PlanOutcome ok = planner.CreatePlan(manifest, tmpDir);
                Assert.False(ok.HasErrors);
                Assert.Single(ok.Plan.ResolvedHmis);

                // Verify deterministic dependency order: Connection -> TagTable -> Screen
                var kinds = ok.Plan.ResolvedHmis[0].ResolvedXmlImports.Select(x => x.Kind).ToList();
                Assert.Equal(new[] { "Connection", "TagTable", "Screen" }, kinds);

                // Duplicate HMI target & invalid XML kind should produce errors
                manifest.Hmis.Add(new HmiOptions
                {
                    TargetDevice = "HMI_1",
                    XmlImports = new List<HmiXmlImportSpec> { new HmiXmlImportSpec { Kind = "BogusKind", File = scrXml } }
                });
                PlanOutcome bad = planner.CreatePlan(manifest, tmpDir);
                Assert.True(bad.HasErrors);
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HMI_DUP_TARGET");
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HMI_XML_KIND");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void Planner_Validates_Hmi_TextLists_Screens_And_Slidein_XmlImports()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-hmi-polish-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string slideXml = Path.Combine(tmpDir, "Top.xml");
            File.WriteAllText(slideXml, "<Document />");

            try
            {
                var manifest = new ProjectManifest
                {
                    Project = new ProjectOptions { Name = "HmiFull", TargetDirectory = tmpDir },
                    Hardware = new HardwareOptions
                    {
                        Devices = new List<DeviceSpec>
                        {
                            new DeviceSpec { Name = "HMI_1", TypeIdentifier = "OrderNumber:6AV2 124-0GC01-0AX0/17.0.0.0" }
                        }
                    },
                    Hmis = new List<HmiOptions>
                    {
                        new HmiOptions
                        {
                            TargetDevice = "HMI_1",
                            Compile = false,
                            XmlImports = new List<HmiXmlImportSpec>
                            {
                                new HmiXmlImportSpec { Kind = "Slidein", File = slideXml }
                            },
                            TextLists = new List<HmiTextListSpec>
                            {
                                new HmiTextListSpec { Name = "Modes", ListRange = "Decimal" }
                            },
                            Screens = new List<HmiScreenSpec>
                            {
                                new HmiScreenSpec { Name = "01_Main", Width = 800, Height = 480 }
                            }
                        }
                    }
                };

                var planner = new ProjectPlanner();
                PlanOutcome ok = planner.CreatePlan(manifest, tmpDir);
                Assert.False(ok.HasErrors);
                Assert.False(ok.Plan.ResolvedHmis[0].Options.Compile);

                // Invalid listRange & non-positive screen size must fail
                manifest.Hmis[0].TextLists.Add(new HmiTextListSpec { Name = "BadList", ListRange = "Hex" });
                manifest.Hmis[0].Screens.Add(new HmiScreenSpec { Name = "BadScreen", Width = 0, Height = 480 });
                PlanOutcome bad = planner.CreatePlan(manifest, tmpDir);
                Assert.True(bad.HasErrors);
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HMI_TEXTLIST_RANGE");
                Assert.Contains(bad.Diagnostics, d => d.Code == "PLAN_HMI_SCREEN_SIZE");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void Planner_Validates_Hmi_Templates_Popups_And_Item_Errors()
        {
            var manifest = new ProjectManifest
            {
                Tia = new TiaOptions { MajorVersion = 17 },
                Project = new ProjectOptions { Name = "HmiValidationDemo", TargetDirectory = "out" },
                Hardware = new HardwareOptions
                {
                    Devices = new List<DeviceSpec>
                    {
                        new DeviceSpec { Name = "HMI_1", TypeIdentifier = "OrderNumber:6AV2 124-0QC02-0AX1/17.0.0.0" }
                    }
                },
                Hmis = new List<HmiOptions>
                {
                    new HmiOptions
                    {
                        TargetDevice = "HMI_1",
                        Templates = new List<HmiScreenSpec>
                        {
                            new HmiScreenSpec { Name = "Tpl_Main", Width = 1280, Height = 800 }
                        },
                        Popups = new List<HmiScreenSpec>
                        {
                            new HmiScreenSpec
                            {
                                Name = "Pop_Bad",
                                Width = 400,
                                Height = 300,
                                Items = new List<HmiScreenItemSpec>
                                {
                                    new HmiScreenItemSpec { Kind = "UnknownWidget" },
                                    new HmiScreenItemSpec { Kind = "SymbolicIOField", Name = "SymNoList" },
                                    new HmiScreenItemSpec
                                    {
                                        Kind = "Button",
                                        Events = new List<HmiEventSpec>
                                        {
                                            new HmiEventSpec
                                            {
                                                Event = "Click",
                                                Actions = new List<HmiActionSpec>
                                                {
                                                    new HmiActionSpec { Function = "BogusAction" }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            };

            PlanOutcome outcome = new ProjectPlanner().CreatePlan(manifest, Environment.CurrentDirectory);
            Assert.True(outcome.HasErrors);
            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HMI_ITEM_KIND");
            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HMI_SYMIO_TEXTLIST");
            Assert.Contains(outcome.Diagnostics, d => d.Code == "PLAN_HMI_EVENT_FUNC");
        }
    }
}
