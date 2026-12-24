using TiaGen.Core.Lad;
using TiaGen.Core.Reporting;
using Xunit;

namespace TiaGen.Core.Tests
{
    public class CyclicInterruptTimingTests
    {
        [Theory]
        [InlineData(100L, 1000L)]
        [InlineData(1L, 1000L)]
        [InlineData(100000L, 1L)]
        [InlineData(60001L, 1L)]
        public void DetectUnit_Recognizes_Unambiguous_Values(long raw, long expectedUnitUs)
        {
            Assert.Equal(expectedUnitUs, CyclicInterruptTiming.DetectUnitUs(raw));
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(500L)]
        [InlineData(60000L)]
        public void DetectUnit_Does_Not_Guess(long raw)
        {
            Assert.Null(CyclicInterruptTiming.DetectUnitUs(raw));
        }

        [Fact]
        public void ToRaw_Rejects_Values_That_Do_Not_Fit_The_Unit()
        {
            Assert.Equal(50L, CyclicInterruptTiming.ToRaw(50000, 1000));
            Assert.Equal(50000L, CyclicInterruptTiming.ToRaw(50000, 1));
            Assert.Null(CyclicInterruptTiming.ToRaw(1500, 1000));
        }

        [Fact]
        public void Check_Is_Silent_Only_When_The_Requested_Value_Is_Active()
        {
            var reading = new CyclicTimingReading
            {
                Block = "Cyclic_PID", Attribute = "CyclicTime", RequestedUs = 50000, RawValue = 50, ActualUs = 50000
            };
            Assert.Null(CyclicInterruptTiming.Check(reading));

            reading.RawValue = 100;
            reading.ActualUs = 100000;
            DiagnosticIssue mismatch = CyclicInterruptTiming.Check(reading);
            Assert.Equal("TIA_OB_TIMING_MISMATCH", mismatch.Code);
            Assert.Equal(DiagnosticSeverity.Warning, mismatch.Severity);

            reading.ActualUs = null;
            Assert.Equal("TIA_OB_TIMING_UNVERIFIED", CyclicInterruptTiming.Check(reading).Code);
        }

        [Fact]
        public void CheckXmlOnly_Warns_Only_For_Cyclic_Obs_With_Timing()
        {
            var spec = new LadBlockSpec { BlockType = "OB", Name = "Cyclic_PID", SecondaryType = "CyclicInterrupt" };
            Assert.Null(CyclicInterruptTiming.CheckXmlOnly(spec));

            spec.CyclicTimeUs = 100000;
            Assert.Equal("LAD_TIMING_NOT_IN_XML", CyclicInterruptTiming.CheckXmlOnly(spec).Code);

            spec.SecondaryType = "Startup";
            Assert.Null(CyclicInterruptTiming.CheckXmlOnly(spec));
        }
    }
}
