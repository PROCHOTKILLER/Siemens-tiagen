using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class LadXmlGeneratorTests
    {
        private static readonly XNamespace NsFlgNet = "http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4";
        private static readonly XNamespace NsInterface = "http://www.siemens.com/automation/Openness/SW/Interface/v5";

        [Fact]
        public void Rejects_Invalid_Lad_Block_Spec()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "BAD",
                Name = "123Invalid",
                AutoNumber = false,
                Number = null,
                Networks = { }
            };

            var issues = LadValidator.Validate(spec);

            Assert.Contains(issues, d => d.Code == "LAD_BLOCK_TYPE");
            Assert.Contains(issues, d => d.Code == "LAD_BLOCK_NAME");
            Assert.Contains(issues, d => d.Code == "LAD_BLOCK_NUMBER");
            Assert.Contains(issues, d => d.Code == "LAD_NO_NETWORKS");
        }

        [Fact]
        public void Rejects_Static_Members_On_Fc_Or_Ob()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FC",
                Name = "FC_Test",
                Interface = new LadInterfaceSpec
                {
                    Static = { new LadMemberSpec { Name = "sMem", DataType = "Bool" } }
                },
                Networks =
                {
                    new LadNetworkSpec
                    {
                        Outputs = { new LadOutputNode { Op = "coil", Tag = "Q_Out" } }
                    }
                }
            };

            var issues = LadValidator.Validate(spec);
            Assert.Contains(issues, d => d.Code == "LAD_STATIC_NON_FB");
        }

        [Fact]
        public void Generates_Valid_V17_SimaticML_For_Fb_With_Or_Timer_Cmp_Edge_SetReset_Move()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FB",
                Name = "FB_ConveyorZone",
                Interface = new LadInterfaceSpec
                {
                    Input =
                    {
                        new LadMemberSpec { Name = "EStopOk", DataType = "Bool" },
                        new LadMemberSpec { Name = "StartBtn", DataType = "Bool" },
                        new LadMemberSpec { Name = "StopBtnNc", DataType = "Bool" },
                        new LadMemberSpec { Name = "JamCount", DataType = "Int" }
                    },
                    Output =
                    {
                        new LadMemberSpec { Name = "MotorRun", DataType = "Bool" },
                        new LadMemberSpec { Name = "StatusCode", DataType = "Int" }
                    },
                    Static =
                    {
                        new LadMemberSpec { Name = "Cfg", DataType = "UDT_ConveyorCfg" },
                        new LadMemberSpec { Name = "sLatched", DataType = "Bool" },
                        new LadMemberSpec { Name = "sEdgeStart", DataType = "Bool" },
                        new LadMemberSpec { Name = "sFault", DataType = "Bool" },
                        new LadMemberSpec { Name = "tStartDelay", DataType = "TON_TIME" }
                    }
                },
                Networks =
                {
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode
                        {
                            Op = "and",
                            Items =
                            {
                                new LadLogicNode { Op = "no", Tag = "#EStopOk" },
                                new LadLogicNode
                                {
                                    Op = "or",
                                    Items =
                                    {
                                        new LadLogicNode { Op = "no", Tag = "#StartBtn" },
                                        new LadLogicNode { Op = "no", Tag = "#sLatched" }
                                    }
                                },
                                new LadLogicNode { Op = "no", Tag = "#StopBtnNc" },
                                new LadLogicNode { Op = "nc", Tag = "#sFault" }
                            }
                        },
                        Outputs =
                        {
                            new LadOutputNode { Op = "coil", Tag = "#sLatched" }
                        }
                    },
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode
                        {
                            Op = "and",
                            Items =
                            {
                                new LadLogicNode { Op = "no", Tag = "#sLatched" },
                                new LadLogicNode { Op = "ton", Instance = "#tStartDelay", Pt = "T#2s" }
                            }
                        },
                        Outputs =
                        {
                            new LadOutputNode { Op = "coil", Tag = "#MotorRun" }
                        }
                    },
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode
                        {
                            Op = "and",
                            Items =
                            {
                                new LadLogicNode { Op = "p_trig", Mem = "#sEdgeStart" },
                                new LadLogicNode { Op = "cmp", Cmp = ">=", DataType = "Int", Left = "#JamCount", Right = "3" }
                            }
                        },
                        Outputs =
                        {
                            new LadOutputNode { Op = "set", Tag = "#sFault" },
                            new LadOutputNode { Op = "move", From = "90", To = "#StatusCode" }
                        }
                    }
                }
            };

            Assert.Empty(LadValidator.Validate(spec));
            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            var doc = XDocument.Parse(xml);

            Assert.Equal("V17", doc.Root.Element("Engineering")?.Attribute("version")?.Value);
            var fb = doc.Root.Element("SW.Blocks.FB");
            Assert.NotNull(fb);
            Assert.Equal("LAD", fb.Element("AttributeList")?.Element("ProgrammingLanguage")?.Value);

            // UDT datatype quoted, TON_TIME has Version="1.0"
            var staticMembers = doc.Descendants(NsInterface + "Section")
                .Single(s => s.Attribute("Name")?.Value == "Static")
                .Elements(NsInterface + "Member")
                .ToList();
            Assert.Equal("\"UDT_ConveyorCfg\"", staticMembers.Single(m => m.Attribute("Name")?.Value == "Cfg").Attribute("Datatype")?.Value);
            Assert.Equal("1.0", staticMembers.Single(m => m.Attribute("Name")?.Value == "tStartDelay").Attribute("Version")?.Value);

            // Verify FlgNet parts and single Powerrail per network
            var flgNets = doc.Descendants(NsFlgNet + "FlgNet").ToList();
            Assert.Equal(3, flgNets.Count);
            foreach (var net in flgNets)
            {
                Assert.Single(net.Descendants(NsFlgNet + "Powerrail"));
            }

            Assert.Contains(doc.Descendants(NsFlgNet + "Part"), p => p.Attribute("Name")?.Value == "O");
            Assert.Contains(doc.Descendants(NsFlgNet + "Part"), p => p.Attribute("Name")?.Value == "TON" && p.Attribute("Version")?.Value == "1.0");
            Assert.Contains(doc.Descendants(NsFlgNet + "Part"), p => p.Attribute("Name")?.Value == "PBox");
            Assert.Contains(doc.Descendants(NsFlgNet + "Part"), p => p.Attribute("Name")?.Value == "Ge");
            Assert.Contains(doc.Descendants(NsFlgNet + "Part"), p => p.Attribute("Name")?.Value == "SCoil");
            Assert.Contains(doc.Descendants(NsFlgNet + "Part"), p => p.Attribute("Name")?.Value == "Move");
        }

        [Fact]
        public void Generates_Valid_Ob_With_Fb_Call_And_OpenCon_For_Unused_Output()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "OB",
                Name = "Main",
                SecondaryType = "ProgramCycle",
                Networks =
                {
                    new LadNetworkSpec
                    {
                        Outputs =
                        {
                            new LadOutputNode
                            {
                                Op = "call",
                                Block = "FB_ConveyorZone",
                                BlockType = "FB",
                                Instance = "DB_Zone1",
                                Parameters =
                                {
                                    new LadCallParamSpec { Name = "StartBtn", Section = "Input", DataType = "Bool", Value = "I_StartZ1" },
                                    new LadCallParamSpec { Name = "MotorRun", Section = "Output", DataType = "Bool", Value = "Q_MotorZ1" },
                                    new LadCallParamSpec { Name = "StatusCode", Section = "Output", DataType = "Int", Value = null }
                                }
                            }
                        }
                    }
                }
            };

            Assert.Empty(LadValidator.Validate(spec));
            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            var doc = XDocument.Parse(xml);

            var ob = doc.Root.Element("SW.Blocks.OB");
            Assert.NotNull(ob);
            Assert.Equal("ProgramCycle", ob.Element("AttributeList")?.Element("SecondaryType")?.Value);
            Assert.Equal("1", ob.Element("AttributeList")?.Element("Number")?.Value);
            Assert.Single(doc.Descendants(NsFlgNet + "Call"));
            Assert.Single(doc.Descendants(NsFlgNet + "OpenCon"));
            Assert.Single(doc.Descendants(NsFlgNet + "Powerrail"));
        }

        [Fact]
        public void Consolidates_Powerrail_Into_Single_Wire_For_Parallel_Or_Branches_At_Left_Rail()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FC",
                Name = "FC_OrAtRail",
                Networks =
                {
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode
                        {
                            Op = "or",
                            Items =
                            {
                                new LadLogicNode { Op = "no", Tag = "I_A" },
                                new LadLogicNode { Op = "no", Tag = "I_B" },
                                new LadLogicNode { Op = "nc", Tag = "I_C" }
                            }
                        },
                        Outputs =
                        {
                            new LadOutputNode { Op = "coil", Tag = "Q_Out" }
                        }
                    }
                }
            };

            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            var doc = XDocument.Parse(xml);

            var powerrailWires = doc.Descendants(NsFlgNet + "Wire")
                .Where(w => w.Element(NsFlgNet + "Powerrail") != null)
                .ToList();

            Assert.Single(powerrailWires);
            Assert.Equal(3, powerrailWires[0].Elements(NsFlgNet + "NameCon").Count());
        }

        [Fact]
        public void ProjectPlanner_Accepts_And_Orders_Lad_And_Xml_Sources_With_Offline_Validation()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "tiagen-lad-plan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                File.WriteAllText(Path.Combine(tempDir, "UDT_Zone.udt"), "TYPE \"UDT_Zone\"\nEND_TYPE");
                File.WriteAllText(Path.Combine(tempDir, "FB_Zone.lad.json"), @"{
  ""blockType"": ""FB"",
  ""name"": ""FB_Zone"",
  ""networks"": [
    { ""logic"": { ""op"": ""no"", ""tag"": ""I_Run"" }, ""outputs"": [ { ""op"": ""coil"", ""tag"": ""Q_Run"" } ] }
  ]
}");
                File.WriteAllText(Path.Combine(tempDir, "Main.lad.json"), @"{
  ""blockType"": ""OB"",
  ""name"": ""Main"",
  ""networks"": [
    { ""outputs"": [ { ""op"": ""coil"", ""tag"": ""Q_Alive"" } ] }
  ]
}");
                File.WriteAllText(Path.Combine(tempDir, "FC_Legacy.xml"), "<Document />");

                var manifest = new ProjectManifest
                {
                    Tia = new TiaOptions { MajorVersion = 17 },
                    Project = new ProjectOptions { Name = "LadPlanTest", TargetDirectory = @"D:\TiaBuilds" },
                    Hardware = new HardwareOptions
                    {
                        Subnets = { new SubnetSpec { Name = "PN_1" } },
                        Devices =
                        {
                            new DeviceSpec
                            {
                                Name = "PLC_1",
                                TypeIdentifier = "OrderNumber:6ES7 511-1AK02-0AB0/V2.9",
                                Ip = new IpConfigSpec { Subnet = "PN_1", Address = "192.168.0.10" }
                            }
                        }
                    },
                    Plc = new PlcOptions
                    {
                        TargetDevice = "PLC_1",
                        Sources =
                        {
                            new ExternalSourceSpec { File = "Main.lad.json" },
                            new ExternalSourceSpec { Kind = "Xml", File = "FC_Legacy.xml" },
                            new ExternalSourceSpec { Kind = "Lad", File = "FB_Zone.lad.json" },
                            new ExternalSourceSpec { Kind = "Udt", File = "UDT_Zone.udt" }
                        }
                    }
                };

                var outcome = new ProjectPlanner().CreatePlan(manifest, tempDir);

                Assert.False(outcome.HasErrors);
                Assert.Equal(4, outcome.Plan.ResolvedSources.Count);
                Assert.Equal("UDT_Zone.udt", outcome.Plan.ResolvedSources[0].SourceName);
                Assert.Equal("Main.lad.json", outcome.Plan.ResolvedSources[3].SourceName);
                Assert.Equal("LadOb", outcome.Plan.ResolvedSources[3].Kind);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}
