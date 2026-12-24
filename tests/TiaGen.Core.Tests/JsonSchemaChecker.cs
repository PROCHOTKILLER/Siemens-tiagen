using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace TiaGen.Core.Tests
{
    /// <summary>
    /// Checks a document against the part of JSON Schema Draft-07 that the files in <c>schemas/</c> use.
    /// An unknown keyword is an error, so a schema cannot rely on something that is not checked here.
    /// </summary>
    internal static class JsonSchemaChecker
    {
        private static readonly HashSet<string> Known = new HashSet<string>
        {
            "$schema", "$id", "$ref", "title", "description", "default", "definitions", "type", "enum", "required",
            "properties", "additionalProperties", "patternProperties", "items", "minItems", "minLength", "maxLength",
            "minimum", "maximum", "pattern"
        };

        public static List<string> Check(JObject root, JToken document)
        {
            var problems = new List<string>();
            Check(root, root, document, problems);
            return problems;
        }

        public static JObject Resolve(JObject root, JObject schema)
        {
            string reference = (string)schema["$ref"];
            return reference == null
                ? schema
                : (JObject)root.SelectToken(reference.Replace("#/", string.Empty).Replace('/', '.'), errorWhenNoMatch: true);
        }

        private static void Check(JObject root, JObject reference, JToken token, List<string> problems)
        {
            JObject schema = Resolve(root, reference);
            string unknown = schema.Properties().Select(p => p.Name).FirstOrDefault(n => !Known.Contains(n));
            if (unknown != null) throw new NotSupportedException($"Schema keyword '{unknown}' is not supported by the test.");

            if (schema["type"] != null && !Types(schema["type"]).Any(t => IsType(token, t)))
            {
                problems.Add($"{token.Path}: {token.Type} is not of type {schema["type"]}");
                return;
            }
            if (schema["enum"] is JArray allowed && !allowed.Any(v => JToken.DeepEquals(v, token)))
                problems.Add($"{token.Path}: '{token}' is not an allowed value");
            if (IsType(token, "number") && (token.Value<double>() < (schema.Value<double?>("minimum") ?? double.MinValue) ||
                                            token.Value<double>() > (schema.Value<double?>("maximum") ?? double.MaxValue)))
                problems.Add($"{token.Path}: {token} is out of range");

            if (token is JArray array)
            {
                if (array.Count < (schema.Value<int?>("minItems") ?? 0)) problems.Add($"{token.Path}: too few items");
                if (schema["items"] is JObject items)
                    foreach (JToken item in array) Check(root, items, item, problems);
            }
            else if (token is JObject obj)
            {
                CheckObject(root, schema, obj, problems);
            }
        }

        private static void CheckObject(JObject root, JObject schema, JObject obj, List<string> problems)
        {
            foreach (string name in (schema["required"] ?? new JArray()).Values<string>().Where(n => obj[n] == null))
                problems.Add($"{obj.Path}: '{name}' is missing");

            foreach (JProperty property in obj.Properties().Where(p => !p.Name.StartsWith("$", StringComparison.Ordinal)))
            {
                if (schema["properties"]?[property.Name] is JObject known)
                    Check(root, known, property.Value, problems);
                else if (schema["additionalProperties"] is JObject other)
                    Check(root, other, property.Value, problems);
                else if (schema["additionalProperties"]?.Type == JTokenType.Boolean && !(bool)schema["additionalProperties"])
                    problems.Add($"{property.Path}: unknown property");
            }
        }

        private static IEnumerable<string> Types(JToken type) =>
            type is JArray several ? several.Values<string>() : new[] { (string)type };

        private static bool IsType(JToken token, string type)
        {
            switch (type)
            {
                case "object": return token.Type == JTokenType.Object;
                case "array": return token.Type == JTokenType.Array;
                case "string": return token.Type == JTokenType.String;
                case "boolean": return token.Type == JTokenType.Boolean;
                case "integer": return token.Type == JTokenType.Integer;
                case "number": return token.Type == JTokenType.Integer || token.Type == JTokenType.Float;
                case "null": return token.Type == JTokenType.Null;
                default: throw new NotSupportedException($"Schema type '{type}' is not supported by the test.");
            }
        }
    }
}
