using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class LadAccessAndWiringTests
    {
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
    }
}
