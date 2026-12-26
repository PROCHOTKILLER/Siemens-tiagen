namespace TiaGen.Core.Manifest
{
    public sealed class ExternalSourceSpec
    {
        /// <summary>Udt | Db | Scl | Awl | Xml | XmlDb | Lad | Ob | XmlOb | LadOb (OB kinds run after InstanceDBs)</summary>
        public string Kind { get; set; }
        public string File { get; set; }
        public string TargetGroup { get; set; }
        public bool KeepOnError { get; set; } = false;
        /// <summary>
        /// For a source that is not an OB but calls technology objects or instance DBs:
        /// import or generate it after those exist, ahead of the OBs.
        /// </summary>
        public bool AfterTechnologyObjects { get; set; } = false;
    }
}
