using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Json;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Mcp
{
    /// <summary>
    /// Checks tool arguments against the schema the server itself publishes.
    /// </summary>
    /// <remarks>
    /// [ARCHITECTURE AND ADR] Supports only what <see cref="McpToolCatalog"/> uses: flat objects with string, integer, boolean and
    /// string-array properties, enum (case-insensitive), minimum and maximum. JSON null means "not given".
    /// </remarks>
    public static class McpArgumentValidator
    {
        public static List<string> Validate(JObject schema, JObject arguments)
        {
            var problems = new List<string>();
            var properties = (JObject)schema["properties"];

            foreach (JProperty argument in arguments.Properties())
            {
                if (!(properties[argument.Name] is JObject definition))
                {
                    string suggestion = TextSuggestion.FindClosest(argument.Name, properties.Properties().Select(p => p.Name));
                    problems.Add(suggestion == null
                        ? TextFormat.Format(CoreText.Mcp_UnknownArgument, argument.Name)
                        : TextFormat.Format(CoreText.Mcp_UnknownArgumentSuggestion, argument.Name, suggestion));
                    continue;
                }

                if (argument.Value.Type != JTokenType.Null)
                    CheckValue(argument.Name, argument.Value, definition, problems);
            }

            foreach (string name in (schema["required"] as JArray ?? new JArray()).Values<string>())
            {
                JToken value = arguments[name];
                if (value == null || value.Type == JTokenType.Null ||
                    (value.Type == JTokenType.String && string.IsNullOrWhiteSpace((string)value)))
                    problems.Add(TextFormat.Format(CoreText.Mcp_ArgumentRequired, name));
            }

            return problems;
        }

        private static void CheckValue(string name, JToken value, JObject definition, List<string> problems)
        {
            string type = (string)definition["type"];
            if (!HasType(value, type))
            {
                problems.Add(TextFormat.Format(CoreText.Mcp_ArgumentType, name, type));
                return;
            }

            if (value is JArray items)
            {
                for (int i = 0; i < items.Count; i++)
                    CheckValue($"{name}[{i}]", items[i], (JObject)definition["items"], problems);
                return;
            }

            if (definition["enum"] is JArray allowed &&
                !allowed.Values<string>().Contains((string)value, StringComparer.OrdinalIgnoreCase))
                problems.Add(TextFormat.Format(CoreText.Mcp_ArgumentValue, name, value, string.Join(", ", allowed.Values<string>())));

            if (type == "integer") CheckRange(name, value, definition, problems);
        }

        private static void CheckRange(string name, JToken value, JObject definition, List<string> problems)
        {
            // [ERROR HANDLING AND EDGE CASES] Compared as double: an integer literal can be larger than long.
            double number = (double)value;
            if (definition["minimum"] != null && number < (double)definition["minimum"])
                problems.Add(TextFormat.Format(CoreText.Mcp_ArgumentMinimum, name, definition["minimum"]));
            if (definition["maximum"] != null && number > (double)definition["maximum"])
                problems.Add(TextFormat.Format(CoreText.Mcp_ArgumentMaximum, name, definition["maximum"]));
        }

        private static bool HasType(JToken value, string type)
        {
            switch (type)
            {
                case "string": return value.Type == JTokenType.String;
                case "integer": return value.Type == JTokenType.Integer;
                case "boolean": return value.Type == JTokenType.Boolean;
                case "array": return value.Type == JTokenType.Array;
                default: throw new InvalidOperationException($"The tool catalog uses an unsupported type '{type}'.");
            }
        }
    }
}
