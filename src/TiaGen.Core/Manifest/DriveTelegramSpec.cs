namespace TiaGen.Core.Manifest
{
    /// <summary>Main PROFIdrive telegram of a drive.</summary>
    public sealed class DriveTelegramSpec
    {
        public int Number { get; set; }
        public int? StartAddressIn { get; set; }
        public int? StartAddressOut { get; set; }
    }
}
