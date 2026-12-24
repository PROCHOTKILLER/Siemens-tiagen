using System;

namespace TiaGen.Core.Reporting
{
    public sealed class CompilerMessageItem
    {
        public string Path { get; set; }
        public string State { get; set; }
        public string Description { get; set; }
        public DateTime TimestampLocal { get; set; }
        public int ErrorCount { get; set; }
        public int WarningCount { get; set; }
    }
}
