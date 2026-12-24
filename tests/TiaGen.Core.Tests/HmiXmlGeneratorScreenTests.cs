using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using TiaGen.Core.Export;
using TiaGen.Core.Hmi;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class HmiXmlGeneratorScreenTests
    {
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
    }
}
