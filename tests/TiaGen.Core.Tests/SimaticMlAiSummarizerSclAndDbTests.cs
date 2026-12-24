using System.Linq;
using TiaGen.Core.Export;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class SimaticMlAiSummarizerSclAndDbTests
    {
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
    }
}
