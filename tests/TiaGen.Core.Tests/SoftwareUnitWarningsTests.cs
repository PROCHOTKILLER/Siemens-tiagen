using System.Collections.Generic;
using TiaGen.Core.Export;
using TiaGen.Core.Reporting;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>A PLC with software units must not look completely read.</summary>
    public sealed class SoftwareUnitWarningsTests
    {
        private readonly List<DiagnosticIssue> _warnings = new List<DiagnosticIssue>();

        [Fact]
        public void Every_PLC_With_Units_Gets_One_Warning_With_Their_Names()
        {
            SoftwareUnitWarnings.Add(new[]
            {
                Plc("PLC_1", "Conveyor", "Press"),
                Plc("PLC_2"),
                new DeviceTopologyInfo { Name = "HMI_1" },
                Plc("PLC_3", "Oven")
            }, _warnings);

            Assert.Equal(2, _warnings.Count);
            Assert.All(_warnings, w => Assert.Equal("PLC_SOFTWARE_UNITS_NOT_READ", w.Code));
            Assert.All(_warnings, w => Assert.Equal(DiagnosticSeverity.Warning, w.Severity));
            Assert.Contains("PLC_1", _warnings[0].Message);
            Assert.Contains("Conveyor, Press", _warnings[0].Message);
            Assert.Contains("PLC_3", _warnings[1].Message);
        }

        [Fact]
        public void No_Units_Give_No_Warning()
        {
            SoftwareUnitWarnings.Add("PLC_1", new List<string>(), _warnings);
            SoftwareUnitWarnings.Add("PLC_1", null, _warnings);

            Assert.Empty(_warnings);
        }

        private static DeviceTopologyInfo Plc(string name, params string[] units) => new DeviceTopologyInfo
        {
            Name = name,
            Plc = new PlcTopologySummary { SoftwareUnits = new List<string>(units) }
        };
    }
}
