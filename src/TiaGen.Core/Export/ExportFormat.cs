using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace TiaGen.Core.Export
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum ExportFormat
    {
        Raw,
        Ai,
        Both
    }
}
