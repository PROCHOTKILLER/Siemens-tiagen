using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace TiaGen.Core.Diff
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum DiffChangeKind
    {
        Added,
        Removed,
        Modified
    }
}
