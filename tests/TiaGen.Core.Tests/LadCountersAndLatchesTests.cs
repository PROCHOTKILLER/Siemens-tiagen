using System.Collections.Generic;
using TiaGen.Core.Export;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class LadCountersAndLatchesTests
    {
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
    }
}
