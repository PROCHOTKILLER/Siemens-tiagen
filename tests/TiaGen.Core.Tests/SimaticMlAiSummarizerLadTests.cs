using System.Collections.Generic;
using TiaGen.Core.Export;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class SimaticMlAiSummarizerLadTests
    {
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
    }
}
