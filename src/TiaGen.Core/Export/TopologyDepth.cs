using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace TiaGen.Core.Export
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum TopologyDepth
    {
        Summary,
        Tree
    }
}
