using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using TiaGen.Core.Lad;
using TiaGen.Core.Localization;
using TiaGen.Core.Planning;
using TiaGen.Core.Reporting;
using TiaGen.Core.Resources;

namespace TiaGen.Openness.Executors
{
    /// <summary>
    /// Checks the timing of imported cyclic interrupt OBs and writes it where TIA Portal allows that.
    /// </summary>
    internal static class CyclicTimingApplier
    {
        /// <summary>Call it outside the transaction: a failure here must not undo the import.</summary>
        public static List<DiagnosticIssue> Apply(PlcSoftware plc, ResolvedPlcPlan plcPlan, List<CyclicTimingReading> readings)
        {
            var issues = new List<DiagnosticIssue>();
            foreach (ResolvedSourceItem item in plcPlan?.ResolvedSources ?? new List<ResolvedSourceItem>())
            {
                if (!SourceKinds.IsLad(item)) continue;

                LadBlockSpec spec = LadValidator.LoadFromFile(item.AbsolutePath);
                if (!CyclicInterruptTiming.IsRequested(spec)) continue;

                List<CyclicTimingReading> blockReadings = CyclicInterruptTiming.CreateReadings(spec);
                string failure = TryApply(plc, spec.Name, blockReadings);

                foreach (CyclicTimingReading reading in blockReadings)
                {
                    readings.Add(reading);
                    DiagnosticIssue issue = CyclicInterruptTiming.Check(reading);
                    if (issue == null) continue;
                    if (failure != null) issue.Details.Add(failure);
                    issues.Add(issue);
                }
            }
            return issues;
        }

        /// <returns>Why the timing could not be read or written; null on success.</returns>
        private static string TryApply(PlcSoftware plc, string obName, List<CyclicTimingReading> readings)
        {
            try
            {
                PlcBlock ob = PlcObjectFinder.FindBlock(plc.BlockGroup, obName);
                if (ob == null) return TextFormat.Format(OpennessText.Block_CyclicObNotFound, obName);
                ReadAndWrite(ob, readings);
                return null;
            }
            catch (Exception ex) when (!(ex is NonRecoverableException))
            {
                return ex.Message;
            }
        }

        private static void ReadAndWrite(IEngineeringObject ob, List<CyclicTimingReading> readings)
        {
            Dictionary<string, EngineeringAttributeInfo> attributes =
                ob.GetAttributeInfos().ToDictionary(info => info.Name, StringComparer.Ordinal);
            if (!attributes.ContainsKey(CyclicInterruptTiming.CyclicTimeAttribute)) return;

            // [ALGORITHM AND MATH] The phase offset uses the same unit, but its usual value of zero does not reveal it.
            long? unitUs = CyclicInterruptTiming.DetectUnitUs(ReadInt64(ob, CyclicInterruptTiming.CyclicTimeAttribute));

            foreach (CyclicTimingReading reading in readings)
            {
                if (!attributes.TryGetValue(reading.Attribute, out EngineeringAttributeInfo info)) continue;

                reading.Writable = info.AccessMode != EngineeringAttributeAccessMode.Read;
                reading.RawValue = ReadInt64(ob, reading.Attribute);
                if (!unitUs.HasValue) continue;
                reading.ActualUs = reading.RawValue * unitUs;

                long? target = CyclicInterruptTiming.ToRaw(reading.RequestedUs, unitUs.Value);
                if (reading.ActualUs == reading.RequestedUs || !reading.Writable || !target.HasValue) continue;

                Type valueType = ob.GetAttribute(reading.Attribute).GetType();
                ob.SetAttribute(reading.Attribute, Convert.ChangeType(target.Value, valueType, CultureInfo.InvariantCulture));
                reading.Written = true;
                reading.RawValue = ReadInt64(ob, reading.Attribute);
                reading.ActualUs = reading.RawValue * unitUs;
            }
        }

        private static long ReadInt64(IEngineeringObject ob, string attribute)
        {
            return Convert.ToInt64(ob.GetAttribute(attribute), CultureInfo.InvariantCulture);
        }
    }
}
