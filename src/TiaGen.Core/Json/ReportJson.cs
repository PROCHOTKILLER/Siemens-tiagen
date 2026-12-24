using Newtonsoft.Json;

namespace TiaGen.Core.Json
{
    /// <summary>The only way results and plans leave the tool as JSON, so passwords are always masked.</summary>
    public static class ReportJson
    {
        public static string Serialize(object value, bool indented = true, bool skipNulls = true)
        {
            return JsonConvert.SerializeObject(
                value,
                indented ? Formatting.Indented : Formatting.None,
                new JsonSerializerSettings
                {
                    NullValueHandling = skipNulls ? NullValueHandling.Ignore : NullValueHandling.Include,
                    ContractResolver = SecretRedactingContractResolver.Instance
                });
        }
    }
}
