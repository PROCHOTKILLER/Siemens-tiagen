using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TiaGen.Core.Mcp
{
    public sealed class McpToolDefinition
    {
        [JsonProperty("name")]
        public string Name { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("inputSchema")]
        public JObject InputSchema { get; set; }
    }
}
