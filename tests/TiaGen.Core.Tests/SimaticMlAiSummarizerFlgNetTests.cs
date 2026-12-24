using System.Linq;
using TiaGen.Core.Export;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class SimaticMlAiSummarizerFlgNetTests
    {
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
    }
}
