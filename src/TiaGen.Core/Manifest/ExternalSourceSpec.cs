namespace TiaGen.Core.Manifest
{
    public sealed class ExternalSourceSpec
    {
        /// <summary>Udt | Db | Scl | Awl | Xml | Lad | Ob | XmlOb | LadOb (OB kinds run after InstanceDBs)</summary>
        public string Kind { get; set; }
        public string File { get; set; }
        public string TargetGroup { get; set; }
        public bool KeepOnError { get; set; } = false;
    }
}
