using TiaGen.Core.Export;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class HmiMlAiSummarizerTests
    {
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
    }
}
