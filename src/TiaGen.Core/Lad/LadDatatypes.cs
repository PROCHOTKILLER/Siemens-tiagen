using System;
using System.Collections.Generic;

namespace TiaGen.Core.Lad
{
    internal static class LadDatatypes
    {
        public static readonly HashSet<string> StandardIecTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Bool", "Byte", "Word", "DWord", "LWord",
            "SInt", "USInt", "Int", "UInt", "DInt", "UDInt", "LInt", "ULInt",
            "Real", "LReal", "Time", "LTime", "S5Time", "Date", "Time_Of_Day", "DTL",
            "Char", "WChar", "String", "WString", "Void",
            "TON_TIME", "TOF_TIME", "TP_TIME", "TONR_TIME",
            "CTU_SINT", "CTD_SINT", "CTUD_SINT",
            "CTU_USINT", "CTD_USINT", "CTUD_USINT",
            "CTU_INT", "CTD_INT", "CTUD_INT",
            "CTU_UINT", "CTD_UINT", "CTUD_UINT",
            "CTU_DINT", "CTD_DINT", "CTUD_DINT",
            "CTU_UDINT", "CTD_UDINT", "CTUD_UDINT"
        };

        public static readonly HashSet<string> VersionedSystemTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "TON_TIME", "TOF_TIME", "TP_TIME", "TONR_TIME",
            "CTU_SINT", "CTD_SINT", "CTUD_SINT",
            "CTU_USINT", "CTD_USINT", "CTUD_USINT",
            "CTU_INT", "CTD_INT", "CTUD_INT",
            "CTU_UINT", "CTD_UINT", "CTUD_UINT",
            "CTU_DINT", "CTD_DINT", "CTUD_DINT",
            "CTU_UDINT", "CTD_UDINT", "CTUD_UDINT"
        };

        public static string NormalizeDatatype(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Bool";
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("\"", StringComparison.Ordinal) && trimmed.EndsWith("\"", StringComparison.Ordinal)) return trimmed;
            if (StandardIecTypes.Contains(trimmed)) return trimmed;
            if (trimmed.StartsWith("Array[", StringComparison.OrdinalIgnoreCase)) return trimmed;
            if (trimmed.StartsWith("String[", StringComparison.OrdinalIgnoreCase)) return trimmed;
            return $"\"{trimmed}\"";
        }
    }
}
