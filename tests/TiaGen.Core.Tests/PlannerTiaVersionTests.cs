using System;
using TiaGen.Core.Manifest;
using TiaGen.Core.Planning;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class PlannerTiaVersionTests
    {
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
    }
}
