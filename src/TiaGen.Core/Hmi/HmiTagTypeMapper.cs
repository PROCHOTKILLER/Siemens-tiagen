namespace TiaGen.Core.Hmi
{
    /// <summary>Maps PLC tag settings to WinCC Comfort/Advanced tag attributes.</summary>
    internal static class HmiTagTypeMapper
    {
        public static string MapAcquisitionTriggerMode(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return "Visible";
            switch (mode.Trim().ToLowerInvariant())
            {
                case "cycliccontinuous":
                case "continuous":
                    return "Continuous";
                case "ondemand":
                    return "OnDemand";
                case "cycliconuse":
                case "visible":
                default:
                    return "Visible";
            }
        }

        public static int? ResolveTagByteLength(string dataType, int? explicitLength)
        {
            if (explicitLength.HasValue && explicitLength.Value > 0)
                return explicitLength.Value;

            if (string.IsNullOrWhiteSpace(dataType))
                return null;

            switch (dataType.Trim().ToLowerInvariant())
            {
                case "bool":
                case "byte":
                case "sint":
                case "usint":
                case "char":
                    return 1;
                case "int":
                case "uint":
                case "word":
                case "wchar":
                    return 2;
                case "dint":
                case "udint":
                case "dword":
                case "real":
                case "time":
                    return 4;
                case "lint":
                case "ulint":
                case "lword":
                case "lreal":
                case "date_and_time":
                case "datetime":
                    return 8;
                case "string":
                case "wstring":
                    return 254;
                default:
                    return null;
            }
        }

        public static string ResolveTagCoding(string dataType)
        {
            switch (dataType.ToLowerInvariant())
            {
                case "real":
                case "lreal":
                    return "IEEE754Float";
                default:
                    return "Binary";
            }
        }

        // [WARNINGS AND CONSEQUENCES] WinCC Comfort/Advanced has no bit-string, Time or String types of its own.
        // DWord, Char and WChar follow the pattern of the other types; no export confirms them yet.
        public static string MapHmiDataType(string dataType)
        {
            switch (dataType.ToLowerInvariant())
            {
                case "byte": return "USInt";
                case "word": return "UInt";
                case "dword": return "UDInt";
                case "time": return "DInt";
                case "char":
                case "wchar":
                case "string": return "WString";
                case "date_and_time": return "DateTime";
                default: return dataType;
            }
        }
    }
}
