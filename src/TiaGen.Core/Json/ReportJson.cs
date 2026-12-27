using Newtonsoft.Json;

namespace TiaGen.Core.Json
{
    /// <summary>
    /// The only way results, plans and exports leave the tool as JSON, so property names are always camelCase and
    /// passwords are always masked.
    /// </summary>
    public static class ReportJson
    {
        /// <param name="asciiOnly">Writes other characters as \uXXXX, for a reader with an unknown code page.</param>
        public static string Serialize(object value, bool indented = true, bool skipNulls = true, bool asciiOnly = false)
        {
            return JsonConvert.SerializeObject(
                value,
                indented ? Formatting.Indented : Formatting.None,
                new JsonSerializerSettings
                {
                    StringEscapeHandling = asciiOnly ? StringEscapeHandling.EscapeNonAscii : StringEscapeHandling.Default,
                    NullValueHandling = skipNulls ? NullValueHandling.Ignore : NullValueHandling.Include,
                    ContractResolver = SecretRedactingContractResolver.Instance
                });
        }
    }
}
