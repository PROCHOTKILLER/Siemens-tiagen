namespace TiaGen.Core.Reporting
{
    /// <summary>Adds the compiler result of one device to the total of the command.</summary>
    public static class CompilerSummaryMerger
    {
        /// <param name="total">Running total, or null for the first device.</param>
        /// <param name="part">Result of one device; null when the device cannot be compiled.</param>
        /// <param name="deviceName">Prefix for message paths; null keeps the paths as they are.</param>
        public static CompilerSummary Merge(CompilerSummary total, CompilerSummary part, string deviceName = null)
        {
            if (part == null) return total;
            if (total == null) total = new CompilerSummary { State = "Success" };

            total.ErrorCount += part.ErrorCount;
            total.WarningCount += part.WarningCount;

            foreach (CompilerMessageItem msg in part.Messages)
            {
                if (!string.IsNullOrWhiteSpace(deviceName))
                    msg.Path = string.IsNullOrWhiteSpace(msg.Path) ? deviceName : $"{deviceName}/{msg.Path}";
                total.Messages.Add(msg);
            }

            if (part.ErrorCount > 0)
                total.State = "Error";
            else if (part.WarningCount > 0 && total.State != "Error")
                total.State = "Warning";

            return total;
        }
    }
}
