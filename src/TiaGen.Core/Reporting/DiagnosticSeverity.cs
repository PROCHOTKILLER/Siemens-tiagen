using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace TiaGen.Core.Reporting
{
    [JsonConverter(typeof(StringEnumConverter))]
    public enum DiagnosticSeverity
    {
        Info,
        Warning,
        Error
    }
}
