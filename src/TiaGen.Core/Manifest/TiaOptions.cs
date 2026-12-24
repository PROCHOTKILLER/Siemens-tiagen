namespace TiaGen.Core.Manifest
{
    public sealed class TiaOptions
    {
        public int MajorVersion { get; set; } = 17;
        public string Mode { get; set; } = "WithoutUserInterface";
        public bool DisableGlobalSearch { get; set; } = true;
    }
}
