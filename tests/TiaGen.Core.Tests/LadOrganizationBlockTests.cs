using System.Collections.Generic;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class LadOrganizationBlockTests
    {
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

        [Theory]
        [InlineData("TimeErrorInterrupt", 80, false)]
        [InlineData("DiagnosticErrorInterrupt", 82, false)]
        [InlineData("PullOrPlugOfModules", 83, false)]
        [InlineData("RackOrStationFailure", 86, false)]
        [InlineData("Startup", 100, true)]
        [InlineData("CyclicInterrupt", 30, true)]
        public void LadCompiler_Omits_AutoNumber_Where_It_Is_ReadOnly(string secondaryType, int number, bool expected)
        {
            var ob = new LadBlockSpec
            {
                BlockType = "OB",
                Name = "Event_OB",
                SecondaryType = secondaryType,
                AutoNumber = false,
                Number = number,
                Networks = new List<LadNetworkSpec>
                {
                    new LadNetworkSpec
                    {
                        Outputs = new List<LadOutputNode> { new LadOutputNode { Op = "set", Tag = "DB_Plant.Event" } }
                    }
                }
            };

            string xml = LadXmlGenerator.GenerateXml(ob, 17);
            Assert.Equal(expected, xml.Contains("<AutoNumber>"));
            Assert.Contains("<Number>" + number + "</Number>", xml);
        }
    }
}
