namespace TiaGen.Core.Manifest
{
    public sealed class StartValueOverrideSpec
    {
        public string DbName { get; set; }
        public string MemberPath { get; set; }
        public object Value { get; set; }
    }
}
