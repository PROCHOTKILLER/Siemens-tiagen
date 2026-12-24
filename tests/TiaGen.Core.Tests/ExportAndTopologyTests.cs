using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using TiaGen.Core.Reporting;
using TiaGen.Core.Runtime;
using TiaGen.Core.Schema;
using TiaGen.Core.Apply;
using TiaGen.Core.Diff;
using TiaGen.Core.Export;
using TiaGen.Core.Manifest;
using TiaGen.Core.Mcp;
using TiaGen.Core.Planning;
using TiaGen.Core.Hmi;
using TiaGen.Core.Lad;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class ExportAndTopologyTests
    {
        [Fact]
        public void Selector_Filters_Devices_By_Role_Group_Prefix_And_Wildcard()
        {
            var plc1 = new DeviceTopologyInfo { Name = "PLC_Line1", Group = "01_Packaging", Role = "PLC" };
            var vfd1 = new DeviceTopologyInfo { Name = "VFD_Conv1", Group = "01_Packaging/Drives", Role = "VFD" };
            var hmi1 = new DeviceTopologyInfo { Name = "HMI_Op1", Group = "01_Packaging", Role = "HMI" };
            var plc2 = new DeviceTopologyInfo { Name = "PLC_Line2", Group = "02_Palletizer", Role = "PLC" };

            var req = new ExportRequest
            {
                GroupPatterns = { "01_Packaging" },
                Roles = { "PLC", "VFD" }
            };

            Assert.True(ExportSelector.MatchesDevice(plc1, req));
            Assert.True(ExportSelector.MatchesDevice(vfd1, req));
            Assert.False(ExportSelector.MatchesDevice(hmi1, req));
            Assert.False(ExportSelector.MatchesDevice(plc2, req));

            var wildcardReq = new ExportRequest
            {
                DevicePatterns = ExportSelector.SplitPatterns(new[] { "PLC_Line*, HMI_*" })
            };
            Assert.True(ExportSelector.MatchesDevice(plc1, wildcardReq));
            Assert.True(ExportSelector.MatchesDevice(hmi1, wildcardReq));
            Assert.True(ExportSelector.MatchesDevice(plc2, wildcardReq));
            Assert.False(ExportSelector.MatchesDevice(vfd1, wildcardReq));
        }

        [Fact]
        public void Selector_Filters_Blocks_By_BlockGroup_Prefix_And_Block_Wildcard()
        {
            var req = new ExportRequest
            {
                BlockGroupPatterns = { "02_Equipment" },
                BlockPatterns = { "FB_*" }
            };

            Assert.True(ExportSelector.MatchesBlock("02_Equipment/Motors", "FB_MotorCtrl", req));
            Assert.True(ExportSelector.MatchesBlock("02_Equipment", "FB_ValveCtrl", req));
            Assert.False(ExportSelector.MatchesBlock("02_Equipment/Motors", "DB_PumpFeedA", req));
            Assert.False(ExportSelector.MatchesBlock("03_Process", "FB_BatchSequencer", req));
        }

        [Fact]
        public void NormalizeScopes_Defaults_To_All_When_No_Scope_Flag_Specified()
        {
            var req = new ExportRequest();
            ExportSelector.NormalizeScopes(req);

            Assert.True(req.ExportHardware);
            Assert.True(req.ExportPlcTags);
            Assert.True(req.ExportPlcTypes);
            Assert.True(req.ExportProgramBlocks);
            Assert.True(req.ExportTechnologyObjects);
            Assert.Equal(12, ExportSelector.GetActiveScopeNames(req).Count);
        }

        [Fact]
        public void NormalizeScopes_Preserves_Explicit_Subset()
        {
            var req = new ExportRequest { ExportHardware = true, ExportPlcTags = true };
            ExportSelector.NormalizeScopes(req);

            Assert.True(req.ExportHardware);
            Assert.True(req.ExportPlcTags);
            Assert.False(req.ExportPlcTypes);
            Assert.False(req.ExportProgramBlocks);
            Assert.False(req.ExportTechnologyObjects);
        }

        [Fact]
        public void Summarizer_Reconstructs_Lad_Fb_Rungs_And_Interface_From_SimaticML()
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
                        new LadMemberSpec { Name = "sJamEdge", DataType = "Bool" },
                        new LadMemberSpec { Name = "tStartDelay", DataType = "TON_TIME" }
                    }
                },
                Networks =
                {
                    new LadNetworkSpec
                    {
                        Title = new Dictionary<string, string> { ["en-US"] = "Start delay" },
                        Logic = new LadLogicNode
                        {
                            Op = "and",
                            Items =
                            {
                                new LadLogicNode { Op = "no", Tag = "#EStopOk" },
                                new LadLogicNode { Op = "ton", Instance = "#tStartDelay", Pt = "#Cfg.StartDelay" }
                            }
                        },
                        Outputs =
                        {
                            new LadOutputNode { Op = "coil", Tag = "#MotorRun" },
                            new LadOutputNode { Op = "move", From = "10", To = "#StatusCode" }
                        }
                    },
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode
                        {
                            Op = "or",
                            Items =
                            {
                                new LadLogicNode { Op = "p_trig", Mem = "#sJamEdge" },
                                new LadLogicNode { Op = "cmp", Cmp = ">=", DataType = "Int", Left = "#JamCount", Right = "3" }
                            }
                        },
                        Outputs =
                        {
                            new LadOutputNode { Op = "set", Tag = "#sLatched" }
                        }
                    }
                }
            };

            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml, "01_Zones", "plc/PLC_1/blocks/01_Zones/FB_ConveyorZone.xml");

            Assert.Equal("FB", summary.Kind);
            Assert.Equal("FB_ConveyorZone", summary.Name);
            Assert.Equal("LAD", summary.ProgrammingLanguage);
            Assert.Equal("01_Zones", summary.Group);
            Assert.Equal(2, summary.Networks.Count);
            Assert.Contains(summary.Networks[0].Rungs, r => r.Contains("TON(#tStartDelay, PT:=#Cfg.StartDelay).Q") && r.Contains("COIL(#MotorRun)"));
            Assert.Contains(summary.Networks[0].Rungs, r => r.Contains("MOVE(10 -> #StatusCode)"));
            Assert.Contains(summary.Networks[1].Rungs, r => r.Contains("P_TRIG(#sJamEdge)") && r.Contains("(#JamCount >= 3)") && r.Contains("SET(#sLatched)"));
        }

        [Fact]
        public void Summarizer_Reconstructs_Lad_Ob_Call_With_OpenCon()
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

            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);

            Assert.Equal("OB", summary.Kind);
            Assert.Equal("ProgramCycle", summary.SecondaryType);
            Assert.Single(summary.Networks);
            Assert.Contains("CALL FB_ConveyorZone(DB_Zone1)(StartBtn:=I_StartZ1, MotorRun=>Q_MotorZ1, StatusCode=>OPEN)", summary.Networks[0].Rungs[0]);
        }

        [Fact]
        public void Summarizer_Extracts_Nested_StartValues_From_InstanceDb_Xml()
        {
            string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Engineering version=""V17"" />
  <SW.Blocks.InstanceDB ID=""0"">
    <AttributeList>
      <InstanceOfName>FB_ConveyorZone</InstanceOfName>
      <Name>DB_Zone1</Name>
      <Number>101</Number>
      <ProgrammingLanguage>DB</ProgrammingLanguage>
      <Interface>
        <Sections xmlns=""http://www.siemens.com/automation/Openness/SW/Interface/v5"">
          <Section Name=""Static"">
            <Member Name=""Cfg"" Datatype=""&quot;UDT_ConveyorCfg&quot;"">
              <Sections>
                <Section Name=""None"">
                  <Member Name=""StartDelay"" Datatype=""Time""><StartValue>T#1s500ms</StartValue></Member>
                </Section>
              </Sections>
            </Member>
          </Section>
        </Sections>
      </Interface>
    </AttributeList>
  </SW.Blocks.InstanceDB>
</Document>";

            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml, "01_Zones");

            Assert.Equal("InstanceDB", summary.Kind);
            Assert.Equal("FB_ConveyorZone", summary.InstanceOfName);
            Assert.Equal(101, summary.Number);
            var cfg = summary.Interface["Static"].Single(m => m.Name == "Cfg");
            Assert.Equal("T#1s500ms", cfg.Members.Single(m => m.Name == "StartDelay").StartValue);
        }

        [Fact]
        public void Summarizer_Reconstructs_Scl_Code_From_StructuredText_Xml()
        {
            string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Engineering version=""V17"" />
  <SW.Blocks.FC ID=""0"">
    <AttributeList>
      <Name>FC_Double</Name>
      <Number>1</Number>
      <ProgrammingLanguage>SCL</ProgrammingLanguage>
    </AttributeList>
    <ObjectList>
      <SW.Blocks.CompileUnit ID=""1"" CompositionName=""CompileUnits"">
        <AttributeList>
          <ProgrammingLanguage>SCL</ProgrammingLanguage>
          <NetworkSource>
            <StructuredText xmlns=""http://www.siemens.com/automation/Openness/SW/NetworkSource/StructuredText/v3"">
              <Access Scope=""LocalVariable""><Symbol><Component Name=""FC_Double"" /></Symbol></Access>
              <Blank />
              <Token Text="":="" />
              <Blank />
              <Access Scope=""LocalVariable""><Symbol><Component Name=""InVal"" /></Symbol></Access>
              <Blank />
              <Token Text=""*"" />
              <Blank />
              <Access Scope=""LiteralConstant""><Constant><ConstantValue>2</ConstantValue></Constant></Access>
              <Token Text="";"" />
            </StructuredText>
          </NetworkSource>
        </AttributeList>
      </SW.Blocks.CompileUnit>
    </ObjectList>
  </SW.Blocks.FC>
</Document>";

            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);

            Assert.Equal("FC", summary.Kind);
            Assert.Equal("#FC_Double := #InVal * 2;", summary.Networks[0].SclCode);
        }

        [Fact]
        public void Summarizer_Handles_Unconnected_OpenCon_Input_Parameters_On_Fb_Call()
        {
            string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Engineering version=""V17"" />
  <SW.Blocks.FC ID=""0"">
    <AttributeList>
      <Name>Hardware</Name>
      <Number>2</Number>
      <ProgrammingLanguage>LAD</ProgrammingLanguage>
    </AttributeList>
    <ObjectList>
      <SW.Blocks.CompileUnit ID=""1"" CompositionName=""CompileUnits"">
        <AttributeList>
          <ProgrammingLanguage>LAD</ProgrammingLanguage>
          <NetworkSource>
            <FlgNet xmlns=""http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4"">
              <Parts>
                <Access Scope=""GlobalVariable"" UId=""21""><Symbol><Component Name=""DBG_Pump_1"" /><Component Name=""nAQ_PumpSpeed"" /></Symbol></Access>
                <Access Scope=""LiteralConstant"" UId=""22""><Constant><ConstantType>Real</ConstantType><ConstantValue>27648.0</ConstantValue></Constant></Access>
                <Access Scope=""GlobalVariable"" UId=""23""><Symbol><Component Name=""nQW64"" /></Symbol></Access>
                <Call UId=""24"">
                  <CallInfo Name=""FB_AnalogOutput"" BlockType=""FB"">
                    <Instance Scope=""GlobalVariable"" UId=""25""><Component Name=""DBI_AnalogInput_AQW64"" /></Instance>
                    <Parameter Name=""nProcent"" Section=""Input"" Type=""Int"" />
                    <Parameter Name=""fParam_Ymin"" Section=""Input"" Type=""Real"" />
                    <Parameter Name=""fParam_Ymax"" Section=""Input"" Type=""Real"" />
                    <Parameter Name=""AnalogOut"" Section=""Output"" Type=""Int"" />
                  </CallInfo>
                </Call>
              </Parts>
              <Wires>
                <Wire UId=""30""><Powerrail /><NameCon UId=""24"" Name=""en"" /></Wire>
                <Wire UId=""31""><IdentCon UId=""21"" /><NameCon UId=""24"" Name=""nProcent"" /></Wire>
                <Wire UId=""32""><OpenCon UId=""26"" /><NameCon UId=""24"" Name=""fParam_Ymin"" /></Wire>
                <Wire UId=""33""><IdentCon UId=""22"" /><NameCon UId=""24"" Name=""fParam_Ymax"" /></Wire>
                <Wire UId=""34""><NameCon UId=""24"" Name=""AnalogOut"" /><IdentCon UId=""23"" /></Wire>
              </Wires>
            </FlgNet>
          </NetworkSource>
        </AttributeList>
      </SW.Blocks.CompileUnit>
    </ObjectList>
  </SW.Blocks.FC>
</Document>";

            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);
            string rung = summary.Networks[0].Rungs.Single();
            Assert.DoesNotContain("?", rung);
            Assert.Contains("fParam_Ymin:=OPEN", rung);
            Assert.Contains("AnalogOut=>nQW64", rung);
        }

        [Fact]
        public void Summarizer_Handles_Eno_Chained_Move_And_Dynamic_System_Part_Boxes_Like_MbServer()
        {
            string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Engineering version=""V17"" />
  <SW.Blocks.OB ID=""0"">
    <AttributeList>
      <Name>Main</Name>
      <Number>1</Number>
      <ProgrammingLanguage>LAD</ProgrammingLanguage>
    </AttributeList>
    <ObjectList>
      <SW.Blocks.CompileUnit ID=""1"" CompositionName=""CompileUnits"">
        <AttributeList>
          <ProgrammingLanguage>LAD</ProgrammingLanguage>
          <NetworkSource>
            <FlgNet xmlns=""http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4"">
              <Parts>
                <Access Scope=""GlobalVariable"" UId=""21""><Symbol><Component Name=""Temp1"" /></Symbol></Access>
                <Access Scope=""GlobalVariable"" UId=""22""><Symbol><Component Name=""MB_1"" /></Symbol></Access>
                <Access Scope=""GlobalVariable"" UId=""23""><Symbol><Component Name=""MB_2"" /></Symbol></Access>
                <Part Name=""Move"" UId=""24""><TemplateValue Name=""Card"" Type=""Cardinality"">1</TemplateValue></Part>
                <Part Name=""Move"" UId=""25""><TemplateValue Name=""Card"" Type=""Cardinality"">1</TemplateValue></Part>
              </Parts>
              <Wires>
                <Wire UId=""30""><Powerrail /><NameCon UId=""24"" Name=""en"" /></Wire>
                <Wire UId=""31""><IdentCon UId=""21"" /><NameCon UId=""24"" Name=""in"" /></Wire>
                <Wire UId=""32""><NameCon UId=""24"" Name=""out1"" /><IdentCon UId=""22"" /></Wire>
                <Wire UId=""33""><NameCon UId=""24"" Name=""eno"" /><NameCon UId=""25"" Name=""en"" /></Wire>
                <Wire UId=""34""><IdentCon UId=""21"" /><NameCon UId=""25"" Name=""in"" /></Wire>
                <Wire UId=""35""><NameCon UId=""25"" Name=""out1"" /><IdentCon UId=""23"" /></Wire>
              </Wires>
            </FlgNet>
          </NetworkSource>
        </AttributeList>
      </SW.Blocks.CompileUnit>
      <SW.Blocks.CompileUnit ID=""2"" CompositionName=""CompileUnits"">
        <AttributeList>
          <ProgrammingLanguage>LAD</ProgrammingLanguage>
          <NetworkSource>
            <FlgNet xmlns=""http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4"">
              <Parts>
                <Access Scope=""GlobalVariable"" UId=""21""><Symbol><Component Name=""AlwaysTRUE"" /></Symbol></Access>
                <Access Scope=""LiteralConstant"" UId=""22""><Constant><ConstantType>Bool</ConstantType><ConstantValue>FALSE</ConstantValue></Constant></Access>
                <Access Scope=""GlobalVariable"" UId=""23""><Symbol><Component Name=""DB_Modbus_Data"" /></Symbol></Access>
                <Access Scope=""GlobalVariable"" UId=""24""><Symbol><Component Name=""DB_Error"" /><Component Name=""Status"" /></Symbol></Access>
                <Part Name=""Contact"" UId=""25"" />
                <Part Name=""MB_SERVER"" Version=""5.2"" UId=""26"">
                  <Instance Scope=""GlobalVariable"" UId=""27""><Component Name=""MB_SERVER_DB"" /></Instance>
                </Part>
              </Parts>
              <Wires>
                <Wire UId=""30""><Powerrail /><NameCon UId=""25"" Name=""in"" /></Wire>
                <Wire UId=""31""><IdentCon UId=""21"" /><NameCon UId=""25"" Name=""operand"" /></Wire>
                <Wire UId=""32""><NameCon UId=""25"" Name=""out"" /><NameCon UId=""26"" Name=""en"" /></Wire>
                <Wire UId=""33""><IdentCon UId=""22"" /><NameCon UId=""26"" Name=""DISCONNECT"" /></Wire>
                <Wire UId=""34""><IdentCon UId=""23"" /><NameCon UId=""26"" Name=""MB_HOLD_REG"" /></Wire>
                <Wire UId=""35""><NameCon UId=""26"" Name=""STATUS"" /><IdentCon UId=""24"" /></Wire>
                <Wire UId=""36""><NameCon UId=""26"" Name=""ERROR"" /><OpenCon UId=""28"" /></Wire>
              </Wires>
            </FlgNet>
          </NetworkSource>
        </AttributeList>
      </SW.Blocks.CompileUnit>
    </ObjectList>
  </SW.Blocks.OB>
</Document>";

            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);

            // Network 1: Both ENO-chained MOVEs emitted cleanly without 'Move(24).eno' noise!
            Assert.Equal(2, summary.Networks[0].Rungs.Count);
            Assert.Equal("MOVE(Temp1 -> MB_1)", summary.Networks[0].Rungs[0]);
            Assert.Equal("MOVE(Temp1 -> MB_2)", summary.Networks[0].Rungs[1]);

            // Network 2: MB_SERVER formatted with its real Instance DB and actual pins, zero '?' or 'in1:='!
            string mbRung = summary.Networks[1].Rungs.Single();
            Assert.DoesNotContain("?", mbRung);
            Assert.DoesNotContain("in1:=", mbRung);
            Assert.Contains("MB_SERVER(MB_SERVER_DB)", mbRung);
            Assert.Contains("DISCONNECT:=FALSE", mbRung);
            Assert.Contains("MB_HOLD_REG:=DB_Modbus_Data", mbRung);
            Assert.Contains("STATUS=>DB_Error.Status", mbRung);
            Assert.Contains("ERROR=>OPEN", mbRung);
        }


        [Fact]
        public void Summarizer_Reconstructs_Scl_Instruction_Calls_And_Array_Indexing()
        {
            string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Engineering version=""V17"" />
  <SW.Blocks.FB ID=""0"">
    <AttributeList>
      <Name>Date_TO_String</Name>
      <Number>5</Number>
      <ProgrammingLanguage>SCL</ProgrammingLanguage>
    </AttributeList>
    <ObjectList>
      <SW.Blocks.CompileUnit ID=""1"" CompositionName=""CompileUnits"">
        <AttributeList>
          <ProgrammingLanguage>SCL</ProgrammingLanguage>
          <NetworkSource>
            <StructuredText xmlns=""http://www.siemens.com/automation/Openness/SW/NetworkSource/StructuredText/v3"">
              <Access Scope=""LocalVariable""><Symbol><Component Name=""DTL"" /></Symbol></Access>
              <Blank Num=""1"" /><Token Text="":="" /><Blank Num=""1"" />
              <Access Scope=""Call"">
                <Instruction Name=""DT_TO_DTL"">
                  <Token Text=""("" />
                  <NamelessParameter>
                    <Access Scope=""LocalVariable""><Symbol><Component Name=""Data"" /></Symbol></Access>
                  </NamelessParameter>
                  <Token Text="")"" />
                </Instruction>
              </Access>
              <Token Text="";"" /><NewLine Num=""1"" />
              <Access Scope=""LocalVariable"">
                <Symbol>
                  <Component Name=""Tablica_in"">
                    <Token Text=""["" />
                    <Access Scope=""LiteralConstant""><Constant><ConstantValue>20</ConstantValue></Constant></Access>
                    <Token Text=""]"" />
                  </Component>
                </Symbol>
              </Access>
              <Blank Num=""1"" /><Token Text="":="" /><Blank Num=""1"" />
              <Access Scope=""LocalVariable"">
                <Symbol>
                  <Component Name=""Tablica_in"">
                    <Token Text=""["" />
                    <Access Scope=""LocalVariable""><Symbol><Component Name=""licznik"" /></Symbol></Access>
                    <Token Text=""]"" />
                  </Component>
                </Symbol>
              </Access>
              <Token Text="";"" />
            </StructuredText>
          </NetworkSource>
        </AttributeList>
      </SW.Blocks.CompileUnit>
    </ObjectList>
  </SW.Blocks.FB>
</Document>";

            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);
            string code = summary.Networks[0].SclCode;

            Assert.DoesNotContain("?", code);
            Assert.Contains("#DTL := DT_TO_DTL(#Data);", code);
            Assert.Contains("#Tablica_in[20] := #Tablica_in[#licznik];", code);
        }

        [Fact]
        public void Summarizer_Handles_GlobalConstant_BitSlice_And_Ctu_Q_Flow()
        {
            string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Engineering version=""V17"" />
  <SW.Blocks.FC ID=""0"">
    <AttributeList>
      <Name>FC_VfdAndAlarms</Name>
      <Number>5</Number>
      <ProgrammingLanguage>LAD</ProgrammingLanguage>
    </AttributeList>
    <ObjectList>
      <SW.Blocks.CompileUnit ID=""1"" CompositionName=""CompileUnits"">
        <AttributeList>
          <ProgrammingLanguage>LAD</ProgrammingLanguage>
          <NetworkSource>
            <FlgNet xmlns=""http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4"">
              <Parts>
                <Access Scope=""GlobalVariable"" UId=""21""><Symbol><Component Name=""Clock_1Hz"" /></Symbol></Access>
                <Access Scope=""LiteralConstant"" UId=""22""><Constant><ConstantType>Int</ConstantType><ConstantValue>60</ConstantValue></Constant></Access>
                <Access Scope=""GlobalVariable"" UId=""23""><Symbol><Component Name=""DB1"" /><Component Name=""Sec"" /></Symbol></Access>
                <Access Scope=""LocalVariable"" UId=""24""><Symbol><Component Name=""Alarm_pomp"" SliceAccessModifier=""x0"" /></Symbol></Access>
                <Access Scope=""GlobalConstant"" UId=""25""><Constant Name=""Line1_VFD1~PROFINET_interface~Standard_telegram_1"" /></Access>
                <Part Name=""Contact"" UId=""30"" />
                <Part Name=""CTU"" Version=""1.0"" UId=""31"">
                  <Instance Scope=""GlobalVariable"" UId=""32""><Component Name=""Licznik_sekund"" /></Instance>
                </Part>
                <Part Name=""Coil"" UId=""33"" />
                <Part Name=""SinaSpeed"" Version=""1.0"" UId=""34"">
                  <Instance Scope=""GlobalVariable"" UId=""35""><Component Name=""SinaSpeed_DB_13"" /></Instance>
                </Part>
              </Parts>
              <Wires>
                <Wire UId=""40""><Powerrail /><NameCon UId=""30"" Name=""in"" /><NameCon UId=""34"" Name=""en"" /></Wire>
                <Wire UId=""41""><IdentCon UId=""21"" /><NameCon UId=""30"" Name=""operand"" /></Wire>
                <Wire UId=""42""><NameCon UId=""30"" Name=""out"" /><NameCon UId=""31"" Name=""CU"" /></Wire>
                <Wire UId=""43""><IdentCon UId=""22"" /><NameCon UId=""31"" Name=""PV"" /></Wire>
                <Wire UId=""44""><NameCon UId=""31"" Name=""CV"" /><IdentCon UId=""23"" /></Wire>
                <Wire UId=""45""><NameCon UId=""31"" Name=""Q"" /><NameCon UId=""33"" Name=""in"" /></Wire>
                <Wire UId=""46""><IdentCon UId=""24"" /><NameCon UId=""33"" Name=""operand"" /></Wire>
                <Wire UId=""47""><IdentCon UId=""25"" /><NameCon UId=""34"" Name=""HWIDSTW"" /></Wire>
              </Wires>
            </FlgNet>
          </NetworkSource>
        </AttributeList>
      </SW.Blocks.CompileUnit>
    </ObjectList>
  </SW.Blocks.FC>
</Document>";

            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);
            var rungs = summary.Networks[0].Rungs;

            Assert.Contains(rungs, r => r.Contains("CTU(Licznik_sekund, PV:=60, CV=>DB1.Sec).Q") && r.Contains("COIL(#Alarm_pomp.%X0)"));
            Assert.Contains(rungs, r => r.Contains("SinaSpeed(SinaSpeed_DB_13)(HWIDSTW:=Line1_VFD1~PROFINET_interface~Standard_telegram_1)"));
        }

        [Fact]
        public void HmiSummarizer_Parses_TagTable_Screen_And_VbScript_Xml()
        {
            string tagTableXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Hmi.Tag.TagTable ID=""0"">
    <AttributeList><Name>HMI_MainTags</Name></AttributeList>
    <ObjectList>
      <Hmi.Tag.Tag ID=""1"" CompositionName=""Tags"">
        <AttributeList><Name>HMI_StartCyklu</Name><AcquisitionMode>CyclicOnUse</AcquisitionMode></AttributeList>
        <LinkList>
          <Connection TargetID=""@OpenLink""><Name>HMI_Connection_1</Name></Connection>
          <ControllerTag TargetID=""@OpenLink""><Name>start_cyklu</Name></ControllerTag>
          <HmiDataType TargetID=""@OpenLink""><Name>Bool</Name></HmiDataType>
          <AcquisitionCycle TargetID=""@OpenLink""><Name>1 s</Name></AcquisitionCycle>
        </LinkList>
      </Hmi.Tag.Tag>
    </ObjectList>
  </Hmi.Tag.TagTable>
</Document>";

            AiHmiTagTableSummary tbl = HmiMlAiSummarizer.SummarizeTagTableXml(tagTableXml, "Main");
            Assert.Equal("HMI_MainTags", tbl.Name);
            Assert.Single(tbl.Tags);
            Assert.Equal("HMI_StartCyklu", tbl.Tags[0].Name);
            Assert.Equal("start_cyklu", tbl.Tags[0].PlcTag);
            Assert.Equal("HMI_Connection_1", tbl.Tags[0].Connection);

            string screenXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Hmi.Screen.Screen ID=""0"">
    <AttributeList><Name>01_MainScreen</Name><Number>1</Number></AttributeList>
    <ObjectList>
      <Hmi.Screen.ScreenLayer ID=""1"">
        <ObjectList>
          <Hmi.Screen.Button ID=""2"">
            <AttributeList><Name>Btn_Start</Name></AttributeList>
            <ObjectList>
              <MultilingualText ID=""3"" CompositionName=""TextOff"">
                <ObjectList>
                  <MultilingualTextItem ID=""4""><AttributeList><Culture>pl-PL</Culture><Text>&lt;body&gt;&lt;p&gt;START CYKLU&lt;/p&gt;&lt;/body&gt;</Text></AttributeList></MultilingualTextItem>
                </ObjectList>
              </MultilingualText>
              <Hmi.Event.Event ID=""5"" CompositionName=""Click"">
                <ObjectList>
                  <Hmi.Event.FunctionListEntry ID=""6"">
                    <AttributeList><Name>SetBit</Name></AttributeList>
                    <ObjectList>
                      <Hmi.Event.FunctionListEntryParameter ID=""7"">
                        <AttributeList><Name>Tag</Name></AttributeList>
                        <LinkList><Value TargetID=""@OpenLink""><Name>HMI_StartCyklu</Name></Value></LinkList>
                      </Hmi.Event.FunctionListEntryParameter>
                    </ObjectList>
                  </Hmi.Event.FunctionListEntry>
                </ObjectList>
              </Hmi.Event.Event>
            </ObjectList>
          </Hmi.Screen.Button>
        </ObjectList>
      </Hmi.Screen.ScreenLayer>
    </ObjectList>
  </Hmi.Screen.Screen>
</Document>";

            AiHmiScreenSummary scr = HmiMlAiSummarizer.SummarizeScreenXml(screenXml);
            Assert.Equal("01_MainScreen", scr.Name);
            Assert.Equal(1, scr.Number);
            Assert.Contains("HMI_StartCyklu", scr.ReferencedTags);
            Assert.Contains("START CYKLU", scr.VisibleTexts);
            Assert.Single(scr.Events);
            Assert.Equal("Btn_Start", scr.Events[0].SourceObject);
            Assert.Equal("SetBit", scr.Events[0].Action);

            string scriptXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document>
  <Hmi.RuntimeScripting.VBScript ID=""0"">
    <AttributeList>
      <Name>LogRecipeCsv</Name>
      <FunctionType>Sub</FunctionType>
      <Code>SmartTags(&quot;Zapis&quot;) = True</Code>
    </AttributeList>
  </Hmi.RuntimeScripting.VBScript>
</Document>";

            AiHmiScriptSummary sc = HmiMlAiSummarizer.SummarizeVbScriptXml(scriptXml);
            Assert.Equal("LogRecipeCsv", sc.Name);
            Assert.Equal("SmartTags(\"Zapis\") = True", sc.Code);
        }


        [Fact]
        public void ExportSelector_Keeps_Cax_OptIn_And_Allows_Standalone_Cax_Scope()
        {
            var allReq = new ExportRequest { AllScopes = true };
            ExportSelector.NormalizeScopes(allReq);
            Assert.False(allReq.ExportCax);
            Assert.True(allReq.ExportHmiAlarms);

            var caxOnly = new ExportRequest { ExportCax = true };
            ExportSelector.NormalizeScopes(caxOnly);
            Assert.True(caxOnly.ExportCax);
            Assert.False(caxOnly.ExportProgramBlocks);
            Assert.Equal(new[] { "cax" }, ExportSelector.GetActiveScopeNames(caxOnly));
        }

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
        public void LadCompiler_Generates_Counters_FlipFlops_And_Tonr_With_Valid_FlgNet()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FB",
                Name = "FB_CountersAndLatches",
                Interface = new LadInterfaceSpec
                {
                    Input = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "Start", DataType = "Bool" },
                        new LadMemberSpec { Name = "Stop", DataType = "Bool" },
                        new LadMemberSpec { Name = "Pulse", DataType = "Bool" },
                        new LadMemberSpec { Name = "ResetCnt", DataType = "Bool" }
                    },
                    Output = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "Running", DataType = "Bool" },
                        new LadMemberSpec { Name = "CountDone", DataType = "Bool" },
                        new LadMemberSpec { Name = "CountVal", DataType = "Int" }
                    },
                    Static = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "sLatch", DataType = "Bool" },
                        new LadMemberSpec { Name = "sCnt", DataType = "CTU_INT" },
                        new LadMemberSpec { Name = "sAccTimer", DataType = "TONR_TIME" }
                    }
                },
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode { Op = "no", Tag = "#Start" },
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode { Op = "sr", Tag = "#sLatch", Reset = "#Stop", Q = "#Running" }
                        }
                    },
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode { Op = "no", Tag = "#Pulse" },
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode
                            {
                                Op = "ctu",
                                Instance = "#sCnt",
                                DataType = "Int",
                                Reset = "#ResetCnt",
                                Pv = "10",
                                Cv = "#CountVal",
                                Q = "#CountDone"
                            }
                        }
                    },
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode { Op = "no", Tag = "#Running" },
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode
                            {
                                Op = "tonr",
                                Instance = "#sAccTimer",
                                Reset = "#ResetCnt",
                                Pt = "T#5s"
                            }
                        }
                    }
                }
            };

            var issues = LadValidator.Validate(spec);
            Assert.Empty(issues);

            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            Assert.Contains("Name=\"Sr\"", xml);
            Assert.Contains("Name=\"CTU\" Version=\"1.0\"", xml);
            Assert.Contains("Name=\"TONR\" Version=\"1.0\"", xml);
            Assert.Contains("Name=\"value_type\" Type=\"Type\">Int<", xml);

            // Round-trip through AI summarizer
            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);
            Assert.Equal("FB_CountersAndLatches", summary.Name);
            Assert.Equal(3, summary.Networks.Count);
            Assert.Contains(summary.Networks[0].Rungs, r => r.Contains("SR(#sLatch") && r.Contains("COIL(#Running)"));
            Assert.Contains(summary.Networks[1].Rungs, r => r.Contains("CTU(#sCnt") && r.Contains("COIL(#CountDone)"));
        }

        [Fact]
        public void LadCompiler_Generates_Math_Convert_NormX_ScaleX_And_InRange_With_Eno_Chaining()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FC",
                Name = "FC_AnalogScaling",
                Interface = new LadInterfaceSpec
                {
                    Input = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "RawAdc", DataType = "Int" },
                        new LadMemberSpec { Name = "Offset", DataType = "Real" }
                    },
                    Output = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "Scaled", DataType = "Real" },
                        new LadMemberSpec { Name = "Adjusted", DataType = "Real" },
                        new LadMemberSpec { Name = "InLimits", DataType = "Bool" }
                    },
                    Temp = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "tNorm", DataType = "Real" },
                        new LadMemberSpec { Name = "tRawReal", DataType = "Real" }
                    }
                },
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode
                            {
                                Op = "norm_x",
                                SrcType = "Int",
                                DestType = "Real",
                                Min = "0",
                                Value = "#RawAdc",
                                Max = "27648",
                                Out = "#tNorm",
                                Then = new List<LadOutputNode>
                                {
                                    new LadOutputNode
                                    {
                                        Op = "scale_x",
                                        SrcType = "Real",
                                        DestType = "Real",
                                        Min = "0.0",
                                        Value = "#tNorm",
                                        Max = "100.0",
                                        Out = "#Scaled",
                                        Then = new List<LadOutputNode>
                                        {
                                            new LadOutputNode
                                            {
                                                Op = "add",
                                                DataType = "Real",
                                                In1 = "#Scaled",
                                                In2 = "#Offset",
                                                Out = "#Adjusted"
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    },
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode
                        {
                            Op = "in_range",
                            DataType = "Real",
                            Min = "10.0",
                            Value = "#Adjusted",
                            Max = "90.0"
                        },
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode { Op = "coil", Tag = "#InLimits" },
                            new LadOutputNode
                            {
                                Op = "convert",
                                SrcType = "Int",
                                DestType = "Real",
                                From = "#RawAdc",
                                To = "#tRawReal"
                            }
                        }
                    }
                }
            };

            var issues = LadValidator.Validate(spec);
            Assert.Empty(issues);

            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            Assert.Contains("Name=\"Normalize\"", xml);
            Assert.Contains("Name=\"Scale_X\"", xml);
            Assert.Contains("Name=\"Add\"", xml);
            Assert.Contains("Name=\"InRange\"", xml);
            Assert.Contains("Name=\"Convert\"", xml);
            Assert.Contains("Name=\"eno\"", xml);

            AiBlockSummary summary = SimaticMlAiSummarizer.SummarizeXml(xml);
            Assert.Equal(2, summary.Networks.Count);
            Assert.Contains(summary.Networks[1].Rungs, r => r.Contains("INRANGE(10.0..90.0, #Adjusted)") && r.Contains("COIL(#InLimits)"));
        }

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
        public void HmiXmlGenerator_Generates_Valid_TagTable_Xml_For_Internal_And_External_Tags()
        {
            var table = new HmiTagTableSpec
            {
                Name = "ProcessTags",
                Tags = new List<HmiTagSpec>
                {
                    new HmiTagSpec
                    {
                        Name = "UI_ScreenIndex",
                        DataType = "Int",
                        StartValue = "0",
                        Comment = new Dictionary<string, string> { ["en-US"] = "Active page index" }
                    },
                    new HmiTagSpec
                    {
                        Name = "PLC_MotorRun",
                        DataType = "Bool",
                        Connection = "HMI_Connection_1",
                        PlcTag = "DB_Process.MotorRun",
                        AcquisitionCycle = "500 ms",
                        AcquisitionMode = "CyclicContinuous"
                    }
                }
            };

            string xml = HmiXmlGenerator.GenerateTagTableXml(table, 17, new[] { "en-US", "pl-PL" });
            Assert.Contains("<Engineering version=\"V17\"", xml);
            Assert.Contains("<Hmi.Tag.TagTable ID=\"0\">", xml);
            Assert.Contains("<Name>ProcessTags</Name>", xml);
            Assert.Contains("<Name>UI_ScreenIndex</Name>", xml);
            Assert.Contains("<StartValue>0</StartValue>", xml);
            Assert.Contains("<DataType TargetID=\"@OpenLink\">", xml);
            Assert.Contains("<Name>PLC_MotorRun</Name>", xml);
            Assert.Contains("<Connection TargetID=\"@OpenLink\">", xml);
            Assert.Contains("<Name>HMI_Connection_1</Name>", xml);
            Assert.Contains("<ControllerTag TargetID=\"@OpenLink\">", xml);
            Assert.Contains("<Name>DB_Process.MotorRun</Name>", xml);
            Assert.Contains("<AcquisitionTriggerMode>Continuous</AcquisitionTriggerMode>", xml);

            // Round-trip through HmiMlAiSummarizer
            AiHmiTagTableSummary summary = HmiMlAiSummarizer.SummarizeTagTableXml(xml, "01_Process");
            Assert.Equal("ProcessTags", summary.Name);
            Assert.Equal(2, summary.Tags.Count);
            Assert.Equal("HMI_Connection_1", summary.Tags[1].Connection);
            Assert.Equal("DB_Process.MotorRun", summary.Tags[1].PlcTag);
        }

        [Theory]
        [InlineData("Bool", "Bool", "Binary", "1")]
        [InlineData("Int", "Int", "Binary", "2")]
        [InlineData("DInt", "DInt", "Binary", "4")]
        [InlineData("Real", "Real", "IEEE754Float", "4")]
        [InlineData("Byte", "USInt", "Binary", "1")]
        [InlineData("Word", "UInt", "Binary", "2")]
        [InlineData("Time", "DInt", "Binary", "4")]
        [InlineData("String", "WString", "Binary", "254")]
        [InlineData("Date_And_Time", "DateTime", "Binary", "8")]
        public void HmiXmlGenerator_Writes_Tag_Coding_Length_And_HmiDataType_Like_TiaPortal(
            string plcType, string hmiType, string coding, string length)
        {
            var table = new HmiTagTableSpec
            {
                Name = "Types",
                Tags = new List<HmiTagSpec>
                {
                    new HmiTagSpec { Name = "Internal", DataType = plcType },
                    new HmiTagSpec { Name = "External", DataType = plcType, Connection = "HMI_Connection_1", PlcTag = "DB_Plant.Value" }
                }
            };

            var tags = System.Xml.Linq.XDocument.Parse(HmiXmlGenerator.GenerateTagTableXml(table))
                .Descendants("Hmi.Tag.Tag").ToList();

            Assert.Equal(2, tags.Count);
            foreach (var tag in tags)
            {
                Assert.Equal(coding, tag.Element("AttributeList").Element("Coding").Value);
                Assert.Equal(length, tag.Element("AttributeList").Element("Length").Value);
                Assert.Equal(hmiType, tag.Element("LinkList").Element("HmiDataType").Element("Name").Value);
            }
            Assert.Equal(hmiType, tags[0].Element("LinkList").Element("DataType").Element("Name").Value);
            Assert.Equal(plcType, tags[1].Element("LinkList").Element("DataType").Element("Name").Value);
        }

        [Fact]
        public void HmiXmlGenerator_Writes_Absolute_Address_After_Length()
        {
            var table = new HmiTagTableSpec
            {
                Name = "Absolute",
                Tags = new List<HmiTagSpec>
                {
                    new HmiTagSpec { Name = "Level", DataType = "Real", Connection = "HMI_Connection_1", Address = "%MD100" }
                }
            };

            var attributes = System.Xml.Linq.XDocument.Parse(HmiXmlGenerator.GenerateTagTableXml(table))
                .Descendants("Hmi.Tag.Tag").Single().Element("AttributeList").Elements().Select(e => e.Name.LocalName);

            Assert.Equal(
                new[] { "AcquisitionTriggerMode", "AddressAccessMode", "Coding", "Length", "LogicalAddress", "Name" },
                attributes);
        }

        [Fact]
        public void HmiXmlGenerator_Generates_Valid_TextList_Xml_With_Xhtml_Entries()
        {
            var list = new HmiTextListSpec
            {
                Name = "MachineModes",
                ListRange = "Decimal",
                Comment = new Dictionary<string, string> { ["en-US"] = "Modes" },
                Entries = new List<HmiTextListEntrySpec>
                {
                    new HmiTextListEntrySpec { From = 0, DefaultEntry = true, Text = new Dictionary<string, string> { ["en-US"] = "Stop", ["pl-PL"] = "Stop" } },
                    new HmiTextListEntrySpec { From = 1, To = 5, Text = new Dictionary<string, string> { ["en-US"] = "Run", ["pl-PL"] = "Praca" } }
                }
            };

            string xml = HmiXmlGenerator.GenerateTextListXml(list, 17, new[] { "en-US", "pl-PL" });
            Assert.Contains("<Hmi.TextGraphicList.TextList ID=\"0\">", xml);
            Assert.Contains("<ListRange>Decimal</ListRange>", xml);
            Assert.Contains("<DefaultEntry>true</DefaultEntry>", xml);
            Assert.Contains("<EntryType>SingleValue</EntryType>", xml);
            Assert.Contains("<EntryType>Range</EntryType>", xml);
            Assert.Contains("<To>5</To>", xml);
            Assert.Contains("<body>", xml);
            Assert.Contains("<p>Run</p>", xml);

            // Verify XML is well-formed and has both entries
            var doc = System.Xml.Linq.XDocument.Parse(xml);
            Assert.Equal(2, doc.Descendants("Hmi.TextGraphicList.TextListEntry").Count());
        }

        [Fact]
        public void HmiXmlGenerator_Generates_Valid_Screen_Xml_With_Layer_And_Items()
        {
            var screen = new HmiScreenSpec
            {
                Name = "01_Main",
                Number = 1,
                Width = 800,
                Height = 480,
                Items = new List<HmiScreenItemSpec>
                {
                    new HmiScreenItemSpec { Kind = "Rectangle", Name = "TopBar", Left = 0, Top = 0, Width = 800, Height = 40, BackColor = "0, 0, 128" },
                    new HmiScreenItemSpec { Kind = "TextField", Name = "Title", Left = 10, Top = 5, Width = 300, Height = 30, FontSize = 18, FontStyle = "Bold", Text = new Dictionary<string, string> { ["en-US"] = "Overview" } }
                }
            };

            string xml = HmiXmlGenerator.GenerateScreenXml(screen, 17, new[] { "en-US", "pl-PL" });
            Assert.Contains("<Hmi.Screen.Screen ID=\"0\">", xml);
            Assert.Contains("<Name>01_Main</Name>", xml);
            Assert.Contains("<Number>1</Number>", xml);
            Assert.Contains("<Hmi.Screen.ScreenLayer", xml);
            Assert.Contains("<Hmi.Screen.Rectangle", xml);
            Assert.Contains("<Hmi.Screen.TextField", xml);
            Assert.Contains("<Hmi.Globalization.MultiLingualFont", xml);
            Assert.Contains("<p>Overview</p>", xml);

            // Round-trip through HmiMlAiSummarizer
            AiHmiScreenSummary summary = HmiMlAiSummarizer.SummarizeScreenXml(xml, "Screen", string.Empty);
            Assert.Equal("01_Main", summary.Name);
            Assert.Equal(1, summary.Number);
            Assert.Contains("Overview", summary.VisibleTexts);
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
        public void ApplyPatchPlanner_Extracts_BlockNames_From_Scl_Xml_And_Lad()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-apply-names-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);

            try
            {
                string sclFile = Path.Combine(tmpDir, "blocks.scl");
                File.WriteAllText(sclFile, "FUNCTION_BLOCK \"FB_Pump\"\nEND_FUNCTION_BLOCK\nDATA_BLOCK \"DB_Pump\"\nEND_DATA_BLOCK\n");

                string xmlFile = Path.Combine(tmpDir, "block.xml");
                File.WriteAllText(xmlFile, "<Document><SW.Blocks.FB ID=\"0\"><AttributeList><Name>FB_XmlPump</Name></AttributeList></SW.Blocks.FB></Document>");

                var sclNames = ApplyPatchPlanner.ExtractBlockNamesFromSourceFile(sclFile);
                Assert.Contains("FB_Pump", sclNames);
                Assert.Contains("DB_Pump", sclNames);

                var xmlNames = ApplyPatchPlanner.ExtractBlockNamesFromSourceFile(xmlFile);
                Assert.Single(xmlNames);
                Assert.Equal("FB_XmlPump", xmlNames[0]);
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void ApplyPatchPlanner_Parses_Cli_Tags_And_StartValues()
        {
            Assert.True(ApplyPatchPlanner.TryParseCliTag("IO_Tags:Motor_Run:Bool:%Q0.0", out string tbl, out TagSpec tag, out string err1));
            Assert.Null(err1);
            Assert.Equal("IO_Tags", tbl);
            Assert.Equal("Motor_Run", tag.Name);
            Assert.Equal("Bool", tag.DataType);
            Assert.Equal("%Q0.0", tag.Address);

            Assert.True(ApplyPatchPlanner.TryParseCliTag("EmergencyStop:Bool:%I0.0", out string defTbl, out TagSpec tag2, out string err2));
            Assert.Null(err2);
            Assert.Equal("Default tag table", defTbl);
            Assert.Equal("EmergencyStop", tag2.Name);

            Assert.False(ApplyPatchPlanner.TryParseCliTag("BrokenTag", out _, out _, out string badTagErr));
            Assert.NotNull(badTagErr);

            Assert.True(ApplyPatchPlanner.TryParseCliStartValue("DB_Process.Zone1.Setpoint=125.5", out StartValueOverrideSpec sv, out string err3));
            Assert.Null(err3);
            Assert.Equal("DB_Process", sv.DbName);
            Assert.Equal("Zone1.Setpoint", sv.MemberPath);
            Assert.Equal("125.5", sv.Value);

            Assert.False(ApplyPatchPlanner.TryParseCliStartValue("NoDot=10", out _, out string badSvErr));
            Assert.NotNull(badSvErr);
        }

        [Fact]
        public void ApplyPatchPlanner_Validates_Patch_Files_And_Merges_Cli_Overrides()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-apply-plan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string fakeProj = Path.Combine(tmpDir, "Demo.ap17");
            string sclFile = Path.Combine(tmpDir, "FB_New.scl");
            string patchFile = Path.Combine(tmpDir, "patch.json");

            File.WriteAllText(fakeProj, "stub");
            File.WriteAllText(sclFile, "FUNCTION_BLOCK \"FB_New\"\nEND_FUNCTION_BLOCK\n");
            File.WriteAllText(patchFile, "{\"targetDevice\":\"PLC_1\",\"plc\":{\"deleteBlocks\":[\"FB_Old\"]}}");

            try
            {
                var req = new ApplyRequest
                {
                    ProjectPath = fakeProj,
                    PatchFile = patchFile,
                    SourceFiles = new List<string> { sclFile },
                    TargetGroup = "02_Motors",
                    CliTags = new List<string> { "IO:Pump_Cmd:Bool:%Q1.0" },
                    CliStartValues = new List<string> { "DB_Config.MaxSpeed=1500" }
                };

                ApplyPlanOutcome outcome = ApplyPatchPlanner.BuildPlan(req);
                Assert.False(outcome.HasErrors);
                Assert.True(outcome.Plan.HasPlcChanges);
                Assert.Equal("PLC_1", outcome.Plan.TargetDevice);
                Assert.Contains("FB_New", outcome.Plan.AffectedBlockNames);
                Assert.Contains("FB_Old", outcome.Plan.AffectedBlockNames);
                Assert.Contains("DB_Config", outcome.Plan.AffectedBlockNames);
                Assert.Single(outcome.Plan.PlcPlan.ResolvedSources);
                Assert.Equal("02_Motors", outcome.Plan.PlcPlan.ResolvedSources[0].TargetGroup);
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void ApplyPatchPlanner_Rejects_Empty_Patch_And_Invalid_Extensions()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-apply-bad-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            string fakeProj = Path.Combine(tmpDir, "Demo.ap17");
            string badFile = Path.Combine(tmpDir, "notes.txt");
            File.WriteAllText(fakeProj, "stub");
            File.WriteAllText(badFile, "hello");

            try
            {
                ApplyPlanOutcome emptyOut = ApplyPatchPlanner.BuildPlan(new ApplyRequest { ProjectPath = fakeProj });
                Assert.True(emptyOut.HasErrors);
                Assert.Contains(emptyOut.Diagnostics, d => d.Code == "APPLY_EMPTY");

                ApplyPlanOutcome badExtOut = ApplyPatchPlanner.BuildPlan(new ApplyRequest
                {
                    ProjectPath = fakeProj,
                    SourceFiles = new List<string> { badFile }
                });
                Assert.True(badExtOut.HasErrors);
                Assert.Contains(badExtOut.Diagnostics, d => d.Code == "APPLY_SRC_EXT");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }

        [Fact]
        public void ApplySafetyGuard_Identifies_Safety_Programming_Languages()
        {
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("F_LAD"));
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("F_FBD"));
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("F_DB"));
            Assert.True(ApplyPatchPlanner.IsSafetyProgrammingLanguage("f_stl"));
            Assert.False(ApplyPatchPlanner.IsSafetyProgrammingLanguage("LAD"));
            Assert.False(ApplyPatchPlanner.IsSafetyProgrammingLanguage("SCL"));
            Assert.False(ApplyPatchPlanner.IsSafetyProgrammingLanguage("DB"));
        }


        [Fact]
        public void McpServer_Handles_Initialize_Ping_ToolsList_And_ToolCall()
        {
            var server = new McpServer((name, args) =>
            {
                if (name == "tiagen_capabilities")
                {
                    return new ToolResult
                    {
                        Command = "capabilities",
                        Ok = true,
                        ExitCode = 0,
                        Data = CapabilitiesProvider.GetCapabilities()
                    };
                }
                return null;
            });

            string initResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}");
            Assert.Contains("\"protocolVersion\":\"2024-11-05\"", initResp);
            Assert.Contains("\"name\":\"tiagen\"", initResp);
            Assert.Contains("\"version\":\"1.1.0\"", initResp);

            Assert.Null(server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"));

            string pingResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}");
            Assert.Contains("\"id\":2", pingResp);
            Assert.Contains("\"result\":{}", pingResp);

            string listResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/list\"}");
            Assert.Contains("tiagen_apply", listResp);
            Assert.Contains("tiagen_diff", listResp);
            Assert.Contains("tiagen_export", listResp);
            Assert.Equal(10, server.Tools.Count);

            string callResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"tiagen_capabilities\",\"arguments\":{}}}");
            Assert.Contains("\"isError\":false", callResp);
            Assert.Contains("1.1.0", callResp);

            string unknownResp = server.HandleJsonRpcMessage("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"tiagen_bogus\",\"arguments\":{}}}");
            Assert.Contains("-32601", unknownResp);
        }

        [Fact]
        public void McpServer_StdioLoop_Supports_Newline_And_ContentLength_Framing()
        {
            var server = new McpServer((name, args) => new ToolResult { Command = name, Ok = true });

            var input1 = new StringReader("{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"ping\"}\n");
            var output1 = new StringWriter();
            server.RunStdioLoop(input1, output1);
            Assert.Contains("\"id\":10", output1.ToString());
            Assert.DoesNotContain("Content-Length:", output1.ToString());

            string body = "{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"ping\"}";
            string framed = $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";
            var input2 = new StringReader(framed);
            var output2 = new StringWriter();
            server.RunStdioLoop(input2, output2);
            Assert.Contains("Content-Length:", output2.ToString());
            Assert.Contains("\"id\":11", output2.ToString());
        }

        [Fact]
        public void SchemaLibrary_Provides_Valid_Draft07_Schemas_For_Manifest_Lad_And_Patch()
        {
            foreach (string kind in SchemaLibrary.SupportedKinds)
            {
                string json = SchemaLibrary.GetSchemaJson(kind);
                var obj = Newtonsoft.Json.Linq.JObject.Parse(json);
                Assert.Equal("http://json-schema.org/draft-07/schema#", obj.Value<string>("$schema"));
                Assert.Equal("object", obj.Value<string>("type"));
                Assert.NotNull(obj["properties"]);
            }

            Assert.Equal("manifest.schema.json", SchemaLibrary.GetDefaultFileName("manifest"));
            Assert.Equal("lad.schema.json", SchemaLibrary.GetDefaultFileName("lad"));
            Assert.Equal("apply-patch.schema.json", SchemaLibrary.GetDefaultFileName("patch"));
            Assert.Throws<ArgumentException>(() => SchemaLibrary.GetSchemaJson("unknown"));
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

        [Fact]
        public void ApplyPatchPlanner_Extracts_Udt_Names_And_Infers_Tia_Version_From_Extension()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tiagen-udt-ext-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);

            try
            {
                string udtFile = Path.Combine(tmpDir, "types.udt");
                File.WriteAllText(udtFile, "TYPE \"UDT_MotorCmd\"\nSTRUCT\n  Start : Bool;\nEND_STRUCT;\nEND_TYPE\n");

                string xmlTypeFile = Path.Combine(tmpDir, "type.xml");
                File.WriteAllText(xmlTypeFile, "<Document><SW.Types.PlcStruct ID=\"0\"><AttributeList><Name>UDT_XmlStatus</Name></AttributeList></SW.Types.PlcStruct></Document>");

                var udtNames = ApplyPatchPlanner.ExtractTypeNamesFromSourceFile(udtFile);
                Assert.Contains("UDT_MotorCmd", udtNames);

                var xmlNames = ApplyPatchPlanner.ExtractTypeNamesFromSourceFile(xmlTypeFile);
                Assert.Contains("UDT_XmlStatus", xmlNames);

                Assert.Equal(17, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap17"));
                Assert.Equal(18, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap18"));
                Assert.Equal(19, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap19"));
                Assert.Equal(20, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.ap20"));
                Assert.Equal(17, ApplyPatchPlanner.InferTiaMajorVersionFromPath("Demo.unknown", 17));
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }


        [Fact]
        public void OpennessVersionSelector_Picks_Lts_V17_PublicApi_Inside_Portal_V18_V19_V20()
        {
            var registryCandidates = new List<OpennessApiCandidate>
            {
                new OpennessApiCandidate { PortalVersionKey = "18.0", PublicApiVersion = "17.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V18\PublicAPI\V17" },
                new OpennessApiCandidate { PortalVersionKey = "18.0", PublicApiVersion = "18.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V18\PublicAPI\V18" },
                new OpennessApiCandidate { PortalVersionKey = "19.0", PublicApiVersion = "17.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V19\PublicAPI\V17" },
                new OpennessApiCandidate { PortalVersionKey = "19.0", PublicApiVersion = "19.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V19\PublicAPI\V19" },
                new OpennessApiCandidate { PortalVersionKey = "20.0", PublicApiVersion = "17.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V20\PublicAPI\V17" },
                new OpennessApiCandidate { PortalVersionKey = "20.0", PublicApiVersion = "20.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V20\PublicAPI\V20" }
            };

            // A V17-compiled binary MUST select PublicAPI\V17 inside Portal V18, V19, and V20 to avoid strong-name FileLoadException
            foreach (int portalMajor in new[] { 18, 19, 20 })
            {
                OpennessResolutionResult res = OpennessVersionSelector.SelectBestCandidate(registryCandidates, portalMajor, compiledApiMajor: 17);
                Assert.NotNull(res);
                Assert.True(res.IsExactAbiMatch);
                Assert.True(res.IsLtsCompatibilityBinding);
                Assert.Equal("17.0.0.0", res.ResolvedPublicApiVersion);
                Assert.EndsWith($@"Portal V{portalMajor}\PublicAPI\V17", res.PublicApiDirectory);
            }

            // A natively V19-compiled binary should select PublicAPI\V19 inside Portal V19
            OpennessResolutionResult native19 = OpennessVersionSelector.SelectBestCandidate(registryCandidates, 19, compiledApiMajor: 19);
            Assert.NotNull(native19);
            Assert.True(native19.IsExactAbiMatch);
            Assert.False(native19.IsLtsCompatibilityBinding);
            Assert.Equal("19.0.0.0", native19.ResolvedPublicApiVersion);

            Assert.Equal(new[] { 18, 19, 20 }, OpennessVersionSelector.GetInstalledSupportedMajors(registryCandidates));
        }

        [Fact]
        public void OpennessVersionSelector_Flags_Abi_Mismatch_When_Lts_Folder_Missing()
        {
            var onlyV20Api = new List<OpennessApiCandidate>
            {
                new OpennessApiCandidate { PortalVersionKey = "20.0", PublicApiVersion = "20.0.0.0", PublicApiDirectory = @"C:\Siemens\Portal V20\PublicAPI\V20" }
            };

            OpennessResolutionResult res = OpennessVersionSelector.SelectBestCandidate(onlyV20Api, targetPortalMajor: 20, compiledApiMajor: 17);
            Assert.NotNull(res);
            Assert.False(res.IsExactAbiMatch);
            Assert.Equal("20.0.0.0", res.ResolvedPublicApiVersion);
        }

        [Fact]
        public void OpennessVersionSelector_Infers_Version_From_ManifestJson_And_Paths()
        {
            Assert.Equal(18, OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 18 } }"));
            Assert.Equal(19, OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 19 } }"));
            Assert.Equal(20, OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 20 } }"));
            Assert.Null(OpennessVersionSelector.InferMajorVersionFromManifestJson("{ \"tia\": { \"majorVersion\": 21 } }"));

            Assert.Equal(18, OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Proj\Line.ap18"));
            Assert.Equal(19, OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Proj\Line.zap19"));
            Assert.Equal(20, OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Lib\Std.al20"));
            Assert.Null(OpennessVersionSelector.InferMajorVersionFromPath(@"D:\Proj\Line.ap21"));
        }

        [Fact]
        public void Planner_Validates_Tia_MajorVersion_Range_V17_To_V20()
        {
            var planner = new ProjectPlanner();
            foreach (int okVer in new[] { 17, 18, 19, 20 })
            {
                var m = new ProjectManifest
                {
                    Tia = new TiaOptions { MajorVersion = okVer },
                    Project = new ProjectOptions { Name = $"DemoV{okVer}", TargetDirectory = "out" }
                };
                PlanOutcome res = planner.CreatePlan(m, Environment.CurrentDirectory);
                Assert.False(res.HasErrors);
                Assert.EndsWith($".ap{okVer}", res.Plan.ExpectedProjectFileAbsolute);
            }

            var v21 = new ProjectManifest
            {
                Tia = new TiaOptions { MajorVersion = 21 },
                Project = new ProjectOptions { Name = "DemoV21", TargetDirectory = "out" }
            };
            PlanOutcome bad21 = planner.CreatePlan(v21, Environment.CurrentDirectory);
            Assert.True(bad21.HasErrors);
            Assert.Contains(bad21.Diagnostics, d => d.Code == "PLAN_TIA_VERSION" && d.Message.Contains("V21"));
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


        [Fact]
        public void HmiXmlGenerator_Generates_Interactive_Button_IoField_SymbolicIoField_And_Switch()
        {
            var screen = new HmiScreenSpec
            {
                Name = "01_Main_Overview",
                Number = 1,
                Template = "Template_Main",
                Width = 1280,
                Height = 800,
                BackColor = "240, 242, 245",
                Items = new List<HmiScreenItemSpec>
                {
                    new HmiScreenItemSpec
                    {
                        Kind = "Button",
                        Name = "Btn_Start",
                        Left = 40, Top = 60, Width = 180, Height = 50,
                        BackColor = "46, 125, 50", ForeColor = "255, 255, 255",
                        Text = new Dictionary<string, string> { ["en-US"] = "START", ["pl-PL"] = "START" },
                        Appearance = new HmiAppearanceAnimationSpec
                        {
                            Tag = "Plant_Running",
                            Ranges = new List<HmiAppearanceRangeSpec>
                            {
                                new HmiAppearanceRangeSpec { From = 1, To = 1, BackColor = "0, 200, 0", ForeColor = "255, 255, 255" }
                            }
                        },
                        Events = new List<HmiEventSpec>
                        {
                            new HmiEventSpec
                            {
                                Event = "Click",
                                Actions = new List<HmiActionSpec>
                                {
                                    new HmiActionSpec { Function = "SetBit", Target = "Cmd_Start" },
                                    new HmiActionSpec { Function = "ActivateScreen", Target = "02_Sections" }
                                }
                            }
                        }
                    },
                    new HmiScreenItemSpec
                    {
                        Kind = "IOField",
                        Name = "IO_TempChamber",
                        Left = 260, Top = 60, Width = 120, Height = 36,
                        Tag = "Chamber_Temp",
                        Mode = "Output",
                        FormatPattern = "s999.9",
                        Unit = "°C"
                    },
                    new HmiScreenItemSpec
                    {
                        Kind = "SymbolicIOField",
                        Name = "Sym_StepEndCond",
                        Left = 420, Top = 60, Width = 280, Height = 40,
                        Tag = "Step_EndCondition",
                        TextList = "Warunek konca kroku",
                        Mode = "InOutput"
                    },
                    new HmiScreenItemSpec
                    {
                        Kind = "Switch",
                        Name = "Sw_HeaterEnable",
                        Left = 40, Top = 140, Width = 180, Height = 40,
                        Tag = "Heater_Enable",
                        Text = new Dictionary<string, string> { ["pl-PL"] = "WYŁ" },
                        TextOn = new Dictionary<string, string> { ["pl-PL"] = "ZAŁ" }
                    }
                }
            };

            string xml = HmiXmlGenerator.GenerateScreenXml(screen, 17, new[] { "en-US", "pl-PL" });

            Assert.Contains("<Hmi.Screen.Screen ", xml);
            Assert.Contains("<Template TargetID=\"@OpenLink\">", xml);
            Assert.Contains("<Name>Template_Main</Name>", xml);
            Assert.Contains("<Hmi.Screen.Button ", xml);
            Assert.Contains("<Name>SetBit</Name>", xml);
            Assert.Contains("<Name>ActivateScreen</Name>", xml);
            Assert.Contains("<Hmi.Dynamic.RangeAppearanceAnimation ", xml);
            Assert.Contains("<Hmi.Screen.IOField ", xml);
            Assert.Contains("<Unit>°C</Unit>", xml);
            Assert.Contains("<Name>Chamber_Temp</Name>", xml);
            Assert.Contains("<Hmi.Screen.SymbolicIOField ", xml);
            Assert.Contains("<Name>Warunek konca kroku</Name>", xml);
            Assert.Contains("<Hmi.Screen.Switch ", xml);
            Assert.Contains("<Name>SwitchOn</Name>", xml);
            Assert.Contains("<Name>SwitchOff</Name>", xml);
            Assert.Contains("<Name>ResetBit</Name>", xml);

            // Only symbolic fields and switches have FlashingOnLimitViolation in TIA Portal exports.
            var doc = System.Xml.Linq.XDocument.Parse(xml);
            Assert.Empty(doc.Descendants("Hmi.Screen.IOField").Descendants("FlashingOnLimitViolation"));
            Assert.Single(doc.Descendants("Hmi.Screen.SymbolicIOField").Descendants("FlashingOnLimitViolation"));

            var symbolicTexts = doc.Descendants("Hmi.Screen.SymbolicIOField").Single().Element("ObjectList")
                .Elements("MultilingualText").Select(e => (string)e.Attribute("CompositionName"));
            Assert.Equal(new[] { "HelpText", "TextOff", "TextOn" }, symbolicTexts);
        }

        [Fact]
        public void HmiXmlGenerator_Generates_ScreenPopup_With_ClosePopup_Self_And_Template()
        {
            var popup = new HmiScreenSpec
            {
                Name = "Popup_SectionCtrl",
                Width = 420,
                Height = 360,
                Items = new List<HmiScreenItemSpec>
                {
                    new HmiScreenItemSpec
                    {
                        Kind = "Button",
                        Name = "Btn_Close",
                        Left = 360, Top = 8, Width = 48, Height = 36,
                        Text = new Dictionary<string, string> { ["en-US"] = "X" },
                        Events = new List<HmiEventSpec>
                        {
                            new HmiEventSpec
                            {
                                Event = "Click",
                                Actions = new List<HmiActionSpec>
                                {
                                    new HmiActionSpec { Function = "ClosePopup" }
                                }
                            }
                        }
                    },
                    new HmiScreenItemSpec
                    {
                        Kind = "Button",
                        Name = "Btn_StepInc",
                        Left = 20, Top = 80, Width = 120, Height = 40,
                        Text = new Dictionary<string, string> { ["en-US"] = "+1" },
                        Events = new List<HmiEventSpec>
                        {
                            new HmiEventSpec
                            {
                                Event = "Click",
                                Actions = new List<HmiActionSpec>
                                {
                                    new HmiActionSpec { Function = "IncreaseTag", Target = "Edit_StepNo", Value = "1" }
                                }
                            }
                        }
                    }
                }
            };

            string popXml = HmiXmlGenerator.GeneratePopupXml(popup, 17, new[] { "en-US", "pl-PL" });
            Assert.Contains("<Hmi.Screen.ScreenPopup ", popXml);
            Assert.Contains("<ScrollbarBackgroundColor>", popXml);
            Assert.Contains("<Name>ShowPopupScreen</Name>", popXml);
            Assert.Contains("<Value TargetID=\"#0\" />", popXml);
            Assert.Contains("<Value Type=\"System.Int32\">0</Value>", popXml);
            Assert.Contains("<Name>IncreaseTag</Name>", popXml);
            Assert.Contains("<Name>Tag</Name>", popXml);
            Assert.DoesNotContain("<Name>Tag (", popXml);
            Assert.Contains("<Value Type=\"System.Double\">1</Value>", popXml);

            var tpl = new HmiScreenSpec
            {
                Name = "Template_Main",
                Width = 1280,
                Height = 800,
                Items = new List<HmiScreenItemSpec>
                {
                    new HmiScreenItemSpec { Kind = "Rectangle", Name = "TopBar", Left = 0, Top = 0, Width = 1280, Height = 56, BackColor = "30, 41, 59" }
                }
            };

            string tplXml = HmiXmlGenerator.GenerateTemplateXml(tpl, 17, new[] { "en-US", "pl-PL" });
            Assert.Contains("<Hmi.Screen.ScreenTemplate ", tplXml);
            Assert.Contains("<Name>Template_Main</Name>", tplXml);
            Assert.DoesNotContain("<Number>", tplXml);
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


        [Fact]
        public void LadCompiler_Generates_Max_Min_And_Limit_With_Eno_Chaining()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FC",
                Name = "FC_MathClamp",
                Interface = new LadInterfaceSpec
                {
                    Input = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "ValA", DataType = "Real" },
                        new LadMemberSpec { Name = "ValB", DataType = "Real" }
                    },
                    Output = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "Clamped", DataType = "Real" }
                    },
                    Temp = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "tMax", DataType = "Real" },
                        new LadMemberSpec { Name = "tMin", DataType = "Real" }
                    }
                },
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode
                            {
                                Op = "max",
                                DataType = "Real",
                                In1 = "0.0",
                                In2 = "#ValA",
                                Out = "#tMax",
                                Then = new List<LadOutputNode>
                                {
                                    new LadOutputNode
                                    {
                                        Op = "min",
                                        DataType = "Real",
                                        In1 = "#tMax",
                                        In2 = "#ValB",
                                        Out = "#tMin",
                                        Then = new List<LadOutputNode>
                                        {
                                            new LadOutputNode
                                            {
                                                Op = "limit",
                                                DataType = "Real",
                                                Min = "0.0",
                                                Value = "#tMin",
                                                Max = "100.0",
                                                Out = "#Clamped"
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            };

            Assert.Empty(LadValidator.Validate(spec));
            string xml = LadXmlGenerator.GenerateXml(spec, 17);

            // Shape taken from TIA Portal V17 exports: versioned library instructions with
            // upper-case pins. TIA Portal V17 rejects the built-in form (Name="Max", pins in1/in2).
            List<XElement> parts = XDocument.Parse(xml).Descendants()
                .Where(e => e.Name.LocalName == "Part" && (string)e.Attribute("Version") == "1.0")
                .ToList();
            Assert.Equal(new[] { "MAX", "MIN", "LIMIT" }, parts.Select(p => (string)p.Attribute("Name")));
            Assert.All(parts, p => Assert.Equal("true", (string)p.Attribute("DisabledENO")));
            Assert.Equal(new[] { "card=2", "value_type=Real" }, TemplateValues(parts[0]));
            Assert.Equal(new[] { "card=2", "value_type=Real" }, TemplateValues(parts[1]));
            Assert.Equal(new[] { "value_type=Real" }, TemplateValues(parts[2]));
            Assert.Equal(new[] { "IN1", "IN2", "OUT", "en", "eno" }, PinNames(xml, parts[0]));
            Assert.Equal(new[] { "IN1", "IN2", "OUT", "en", "eno" }, PinNames(xml, parts[1]));
            Assert.Equal(new[] { "IN", "MN", "MX", "OUT", "en" }, PinNames(xml, parts[2]));
        }

        private static IEnumerable<string> TemplateValues(XElement part) =>
            part.Elements().Where(e => e.Name.LocalName == "TemplateValue")
                .Select(e => $"{(string)e.Attribute("Name")}={e.Value}");

        private static IEnumerable<string> PinNames(string xml, XElement part) =>
            XDocument.Parse(xml).Descendants()
                .Where(e => e.Name.LocalName == "NameCon" && (string)e.Attribute("UId") == (string)part.Attribute("UId"))
                .Select(e => (string)e.Attribute("Name"))
                .OrderBy(n => n, StringComparer.Ordinal);

        [Fact]
        public void LadCompiler_Wires_Unconnected_Inputs_And_Outputs_Source_First()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FC",
                Name = "FC_OpenPins",
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode
                            {
                                Op = "call",
                                Block = "PID_Compact",
                                BlockType = "SystemFB",
                                Version = "2.3",
                                Instance = "PID_1",
                                Parameters = new List<LadCallParamSpec>
                                {
                                    new LadCallParamSpec { Name = "Disturbance", Section = "Input", DataType = "Real" },
                                    new LadCallParamSpec { Name = "Mode", Section = "InOut", DataType = "Int" },
                                    new LadCallParamSpec { Name = "Error", Section = "Output", DataType = "Bool" }
                                }
                            }
                        }
                    }
                }
            };

            Assert.Empty(LadValidator.Validate(spec));
            var wires = XDocument.Parse(LadXmlGenerator.GenerateXml(spec, 17)).Descendants()
                .Where(e => e.Name.LocalName == "Wire" && e.Elements().Any(c => c.Name.LocalName == "OpenCon"))
                .ToDictionary(
                    w => (string)w.Elements().Single(c => c.Name.LocalName == "NameCon").Attribute("Name"),
                    w => w.Elements().First().Name.LocalName);

            Assert.Equal("OpenCon", wires["Disturbance"]);
            Assert.Equal("OpenCon", wires["Mode"]);
            Assert.Equal("NameCon", wires["Error"]);
        }

        [Fact]
        public void LadCompiler_Generates_Indexed_Array_And_BitSlice_Access_In_FlgNet()
        {
            var spec = new LadBlockSpec
            {
                BlockType = "FB",
                Name = "FB_RecipeAndAlarms",
                Interface = new LadInterfaceSpec
                {
                    Input = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "AlarmTrip", DataType = "Bool" },
                        new LadMemberSpec { Name = "StepIdx", DataType = "Int" }
                    },
                    Output = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "ActiveTempSP", DataType = "Real" }
                    },
                    Static = new List<LadMemberSpec>
                    {
                        new LadMemberSpec { Name = "AlarmWord", DataType = "Word" }
                    }
                },
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode { Op = "move", DataType = "Real", From = "DB_Recipe.Steps[DB_Plant.CurrentStep].TempSP", To = "#ActiveTempSP" },
                            new LadOutputNode { Op = "move", DataType = "Real", From = "DB_Recipe.Steps[0].TempSP", To = "DB_Modbus.Regs[2]" }
                        }
                    },
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode { Op = "no", Tag = "#AlarmTrip" },
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode { Op = "coil", Tag = "#AlarmWord.%X3" }
                        }
                    }
                }
            };

            Assert.Empty(LadValidator.Validate(spec));
            string xml = LadXmlGenerator.GenerateXml(spec, 17);
            Assert.Contains("Name=\"Steps\" AccessModifier=\"Array\"", xml);
            Assert.Contains("Name=\"CurrentStep\"", xml);
            Assert.Contains("<ConstantType>DInt</ConstantType>", xml);
            Assert.Contains("Name=\"Regs\" AccessModifier=\"Array\"", xml);
            Assert.Contains("Name=\"AlarmWord\" SliceAccessModifier=\"x3\"", xml);
        }

        [Fact]
        public void LadCompiler_Generates_CyclicInterrupt_OB30_And_Startup_OB100_Interfaces()
        {
            var ob30 = new LadBlockSpec
            {
                BlockType = "OB",
                Name = "Regulatory_PID",
                SecondaryType = "CyclicInterrupt",
                AutoNumber = false,
                Number = 30,
                CyclicTimeUs = 100000,
                PhaseOffsetUs = 0,
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Logic = new LadLogicNode { Op = "no", Tag = "DB_Plant.Running" },
                        Outputs = new List<LadOutputNode>
                        {
                            new LadOutputNode
                            {
                                Op = "call",
                                Block = "PID_Temp",
                                BlockType = "SystemFB",
                                Version = "1.1",
                                Instance = "PID_Temp_1",
                                Parameters = new List<LadCallParamSpec>
                                {
                                    new LadCallParamSpec { Name = "Setpoint", Section = "Input", DataType = "Real", Value = "DB_Plant.TempSP" },
                                    new LadCallParamSpec { Name = "Input", Section = "Input", DataType = "Real", Value = "DB_Plant.TempPV" },
                                    new LadCallParamSpec { Name = "OutputHeat", Section = "Output", DataType = "Real", Value = "DB_Plant.ValveOut" },
                                    new LadCallParamSpec { Name = "Error", Section = "Output", DataType = "Bool", Value = null }
                                }
                            }
                        }
                    }
                }
            };

            Assert.Empty(LadValidator.Validate(ob30));
            string xml30 = LadXmlGenerator.GenerateXml(ob30, 17);
            Assert.Contains("<SecondaryType>CyclicInterrupt</SecondaryType>", xml30);
            Assert.Contains("Name=\"Event_Count\"", xml30);
            Assert.Contains("<Part Name=\"PID_Temp\" Version=\"1.1\" UId=", xml30);

            // TIA Portal V17 rejects the import of an OB with a plain CyclicTime attribute.
            ob30.PhaseOffsetUs = 5000;
            string xmlWithPhase = LadXmlGenerator.GenerateXml(ob30, 17);
            Assert.DoesNotContain("CyclicTime", xmlWithPhase);
            Assert.DoesNotContain("PhaseOffset", xmlWithPhase);

            var ob100 = new LadBlockSpec
            {
                BlockType = "OB",
                Name = "Startup",
                SecondaryType = "Startup",
                AutoNumber = false,
                Number = 100,
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Outputs = new List<LadOutputNode> { new LadOutputNode { Op = "set", Tag = "DB_Plant.Initialized" } }
                    }
                }
            };

            string xml100 = LadXmlGenerator.GenerateXml(ob100, 17);
            Assert.Contains("<SecondaryType>Startup</SecondaryType>", xml100);
            Assert.Contains("Name=\"LostRetentive\"", xml100);
            Assert.Contains("Name=\"LostRTC\"", xml100);
        }

    }
}
