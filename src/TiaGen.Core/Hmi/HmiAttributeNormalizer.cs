namespace TiaGen.Core.Hmi
{
    /// <summary>Normalizes user-written alignment and mode values to WinCC names.</summary>
    internal static class HmiAttributeNormalizer
    {
        public static string NormalizeHAlign(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            switch (value.Trim().ToLowerInvariant())
            {
                case "left": return "Left";
                case "center": return "Center";
                case "right": return "Right";
                default: return fallback;
            }
        }

        public static string NormalizeVAlign(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            switch (value.Trim().ToLowerInvariant())
            {
                case "top": return "Top";
                case "middle": return "Middle";
                case "bottom": return "Bottom";
                default: return fallback;
            }
        }

        public static string NormalizeIoMode(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            switch (value.Trim().ToLowerInvariant())
            {
                case "input": return "Input";
                case "output": return "Output";
                case "inoutput":
                case "inputoutput": return "InOutput";
                default: return fallback;
            }
        }
    }
}
