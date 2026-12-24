using System;
using System.Collections.Generic;
using TiaGen.Core.Reporting;

namespace TiaGen.Core.Lad
{
    /// <summary>What TIA Portal reports for one timing attribute of a cyclic interrupt OB.</summary>
    public sealed class CyclicTimingReading
    {
        public string Block { get; set; }
        public string Attribute { get; set; }
        public int RequestedUs { get; set; }
        /// <summary>Value as returned by Openness, in the unit used by this CPU and TIA version.</summary>
        public long? RawValue { get; set; }
        /// <summary>Null when the value or its unit could not be determined.</summary>
        public long? ActualUs { get; set; }
        public bool Writable { get; set; }
        /// <summary>True when TiaGen wrote the requested value.</summary>
        public bool Written { get; set; }
    }

    /// <summary>
    /// Timing rules for cyclic interrupt OBs. TIA Portal V17 rejects CyclicTime in an imported OB
    /// unless it is marked ReadOnly, and ignores attributes marked that way. The generated XML therefore
    /// carries no timing; the value is checked, and written where TIA Portal allows it, after the import.
    /// </summary>
    public static class CyclicInterruptTiming
    {
        public const string CyclicTimeAttribute = "CyclicTime";
        public const string PhaseOffsetAttribute = "PhaseOffset";

        // Milliseconds range from 1 to 60000; no CPU accepts a cycle below 250 microseconds.
        private const long LowestCycleUs = 250;
        private const long HighestCycleMs = 60000;

        public static bool IsRequested(LadBlockSpec spec)
        {
            return spec != null &&
                   string.Equals(spec.BlockType, "OB", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(spec.SecondaryType, "CyclicInterrupt", StringComparison.OrdinalIgnoreCase) &&
                   (spec.CyclicTimeUs.HasValue || spec.PhaseOffsetUs.HasValue);
        }

        /// <summary>One reading, still without a value from TIA Portal, per requested attribute.</summary>
        public static List<CyclicTimingReading> CreateReadings(LadBlockSpec spec)
        {
            var readings = new List<CyclicTimingReading>();
            if (!IsRequested(spec)) return readings;
            if (spec.CyclicTimeUs.HasValue)
                readings.Add(new CyclicTimingReading { Block = spec.Name, Attribute = CyclicTimeAttribute, RequestedUs = spec.CyclicTimeUs.Value });
            if (spec.PhaseOffsetUs.HasValue)
                readings.Add(new CyclicTimingReading { Block = spec.Name, Attribute = PhaseOffsetAttribute, RequestedUs = spec.PhaseOffsetUs.Value });
            return readings;
        }

        /// <summary>
        /// Openness returns the cycle in microseconds or milliseconds, depending on CPU and TIA version.
        /// Returns the number of microseconds per unit, or null when the value fits both units.
        /// </summary>
        public static long? DetectUnitUs(long rawCyclicTime)
        {
            if (rawCyclicTime <= 0) return null;
            if (rawCyclicTime < LowestCycleUs) return 1000;
            if (rawCyclicTime > HighestCycleMs) return 1;
            return null;
        }

        /// <summary>Converts a requested value to the unit used by TIA Portal; null when it is not a whole number.</summary>
        public static long? ToRaw(int requestedUs, long unitUs)
        {
            return requestedUs % unitUs == 0 ? requestedUs / unitUs : (long?)null;
        }

        /// <summary>Returns a warning unless the reading proves that the requested value is active.</summary>
        public static DiagnosticIssue Check(CyclicTimingReading reading)
        {
            if (reading == null) throw new ArgumentNullException(nameof(reading));
            if (reading.ActualUs == reading.RequestedUs) return null;

            if (reading.ActualUs.HasValue)
            {
                return Warning("TIA_OB_TIMING_MISMATCH",
                    $"OB '{reading.Block}': {reading.Attribute} is {reading.ActualUs} us, requested {reading.RequestedUs} us. " +
                    "Set it in the OB properties in TIA Portal.",
                    reading.Block);
            }

            string raw = reading.RawValue.HasValue ? $" TIA Portal returned {reading.RawValue}, unit unknown." : string.Empty;
            return Warning("TIA_OB_TIMING_UNVERIFIED",
                $"OB '{reading.Block}': {reading.Attribute} could not be verified, requested {reading.RequestedUs} us.{raw} " +
                "Check it in the OB properties in TIA Portal.",
                reading.Block);
        }

        /// <summary>Warning for output that is imported without TiaGen; null when the block requests no timing.</summary>
        public static DiagnosticIssue CheckXmlOnly(LadBlockSpec spec)
        {
            if (!IsRequested(spec)) return null;
            return Warning("LAD_TIMING_NOT_IN_XML",
                $"OB '{spec.Name}': the XML does not contain cyclicTimeUs and phaseOffsetUs, because TIA Portal does not import them. " +
                "Use 'build' or 'apply', or set them in the OB properties.",
                spec.Name);
        }

        private static DiagnosticIssue Warning(string code, string message, string path)
        {
            return new DiagnosticIssue
            {
                Code = code,
                Severity = DiagnosticSeverity.Warning,
                Message = message,
                Path = path,
                Details = new List<string>()
            };
        }
    }
}
