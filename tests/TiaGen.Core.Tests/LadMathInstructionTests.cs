using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using TiaGen.Core.Export;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class LadMathInstructionTests
    {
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
    }
}
