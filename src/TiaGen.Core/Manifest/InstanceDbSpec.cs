namespace TiaGen.Core.Manifest
{
    public sealed class InstanceDbSpec
    {
        public string Name { get; set; }
        public string FbName { get; set; }
        public bool AutoNumber { get; set; } = true;
        public int Number { get; set; } = 1;
        public string TargetGroup { get; set; }
    }
}
