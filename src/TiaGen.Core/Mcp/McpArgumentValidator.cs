using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TiaGen.Core.Json;

namespace TiaGen.Core.Mcp
{
    /// <summary>
    /// Checks tool arguments against the schema the server itself publishes.
    /// </summary>
    /// <remarks>
    /// Supports only what <see cref="McpToolCatalog"/> uses: flat objects with string, integer, boolean and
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
                    problems.Add($"Unknown argument '{argument.Name}'" +
                                 (suggestion == null ? "." : $", did you mean '{suggestion}'?"));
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
                    problems.Add($"Argument '{name}' is required.");
            }

            return problems;
        }

        private static void CheckValue(string name, JToken value, JObject definition, List<string> problems)
        {
            string type = (string)definition["type"];
            if (!HasType(value, type))
            {
                problems.Add($"Argument '{name}' must be of type {type}.");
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
                problems.Add($"Argument '{name}' has the value '{value}'. Allowed: {string.Join(", ", allowed.Values<string>())}.");

            if (type == "integer") CheckRange(name, value, definition, problems);
        }

        private static void CheckRange(string name, JToken value, JObject definition, List<string> problems)
        {
            // Compared as double: an integer literal can be larger than long.
            double number = (double)value;
            if (definition["minimum"] != null && number < (double)definition["minimum"])
                problems.Add($"Argument '{name}' must be at least {definition["minimum"]}.");
            if (definition["maximum"] != null && number > (double)definition["maximum"])
                problems.Add($"Argument '{name}' must be at most {definition["maximum"]}.");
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
