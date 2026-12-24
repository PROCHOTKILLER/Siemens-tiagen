using System.Collections.Generic;

namespace TiaGen.Core.Export
{
    public sealed class VfdTopologySummary
    {
        public int DriveObjectsCount { get; set; }
        public int TelegramsCount { get; set; }
        public List<string> DriveObjects { get; set; } = new List<string>();
        public List<string> Telegrams { get; set; } = new List<string>();
    }
}
