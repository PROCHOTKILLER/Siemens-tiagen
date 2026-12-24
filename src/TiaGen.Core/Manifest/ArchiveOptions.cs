namespace TiaGen.Core.Manifest
{
    public sealed class ArchiveOptions
    {
        public bool Enabled { get; set; } = false;
        public string FileName { get; set; }
        /// <summary>Compressed | DiscardRestorableDataAndCompressed</summary>
        public string Mode { get; set; } = "DiscardRestorableDataAndCompressed";
    }
}
