namespace TiaGen.Core.Manifest
{
    public sealed class ProjectOptions
    {
        public string Name { get; set; }
        public string TargetDirectory { get; set; }
        /// <summary>CreateNew | CreateOrOverwrite | OpenExisting | RetrieveTemplate</summary>
        public string Mode { get; set; } = "CreateOrOverwrite";
        public string TemplateArchive { get; set; }
        public string Author { get; set; } = "TiaGen";
        public string Comment { get; set; }
        public bool SimulationSupport { get; set; } = true;
        public LanguageOptions Languages { get; set; } = new LanguageOptions();
        public ArchiveOptions Archive { get; set; } = new ArchiveOptions();
        /// <summary>Folder with exported project graphics (*.xml), imported before the HMI stations.</summary>
        public string GraphicsDirectory { get; set; }
    }
}
