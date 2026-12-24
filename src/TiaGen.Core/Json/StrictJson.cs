using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace TiaGen.Core.Json
{
    /// <summary>
    /// Reads user-written JSON (manifest, patch, .lad.json) and rejects fields the model does not know.
    /// </summary>
    /// <remarks>
    /// A silently ignored typo ("complie": false) changes what gets written to a PLC project.
    /// Fields starting with '$' ("$schema", "$comment") are allowed anywhere.
    /// </remarks>
    public static class StrictJson
    {
        private static readonly JsonSerializerSettings SerializerSettings = new JsonSerializerSettings
        {
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            // "tags": null means the same as leaving the field out, so lists are never null.
            NullValueHandling = NullValueHandling.Ignore,
            DateParseHandling = DateParseHandling.None
        };

        private static readonly DefaultContractResolver Contracts = new DefaultContractResolver();

        public static T Deserialize<T>(string json, string sourceName) where T : class
        {
            JToken root = Parse(json, sourceName);

            var problems = new List<string>();
            Check(root, typeof(T), problems);
            if (problems.Count > 0)
            {
                throw new InvalidDataException(
                    $"'{sourceName}' contains {problems.Count} invalid field(s): {string.Join(" ", problems)}");
            }

            // Deserialized from the text, not from the token tree: "100.0" must not turn into "100".
            T result;
            try
            {
                result = JsonConvert.DeserializeObject<T>(json, SerializerSettings);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"'{sourceName}': {ex.Message}", ex);
            }

            return result ?? throw new InvalidDataException($"'{sourceName}' is empty.");
        }

        private static JToken Parse(string json, string sourceName)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json ?? string.Empty))
                {
                    DateParseHandling = DateParseHandling.None
                })
                {
                    JToken root = JToken.Load(reader, new JsonLoadSettings
                    {
                        LineInfoHandling = LineInfoHandling.Load,
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                    });
                    while (reader.Read())
                    {
                        if (reader.TokenType != JsonToken.Comment)
                            throw new JsonReaderException($"Unexpected content after the JSON document, line {reader.LineNumber}.");
                    }
                    return root;
                }
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"'{sourceName}' is not valid JSON: {ex.Message}", ex);
            }
        }

        private static void Check(JToken token, Type type, List<string> problems)
        {
            if (token == null || type == null || type == typeof(object)) return;

            JsonContract contract = Contracts.ResolveContract(type);
            if (token is JArray array && contract is JsonArrayContract arrayContract)
            {
                foreach (JToken item in array)
                {
                    if (item.Type == JTokenType.Null)
                        problems.Add($"list item '{item.Path}'{Line(item)} is null.");
                    else
                        Check(item, arrayContract.CollectionItemType, problems);
                }
                return;
            }

            if (!(token is JObject obj)) return;

            if (contract is JsonDictionaryContract dictionary)
            {
                foreach (JProperty property in obj.Properties())
                    Check(property.Value, dictionary.DictionaryValueType, problems);
                return;
            }

            if (contract is JsonObjectContract objectContract)
                CheckObject(obj, objectContract, problems);
        }

        private static void CheckObject(JObject obj, JsonObjectContract contract, List<string> problems)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JProperty property in obj.Properties())
            {
                if (property.Name.StartsWith("$", StringComparison.Ordinal)) continue;

                JsonProperty known = contract.Properties.GetClosestMatchProperty(property.Name);
                if (known == null || known.Ignored || !known.Writable)
                {
                    string suggestion = TextSuggestion.FindClosest(
                        property.Name,
                        contract.Properties.Where(p => !p.Ignored && p.Writable).Select(p => ToCamelCase(p.PropertyName)));
                    problems.Add($"unknown field '{property.Path}'{Line(property)}" +
                                 (suggestion == null ? "." : $", did you mean '{suggestion}'?"));
                    continue;
                }

                if (!seen.Add(known.PropertyName))
                {
                    problems.Add($"field '{property.Path}'{Line(property)} is given more than once.");
                    continue;
                }

                Check(property.Value, known.PropertyType, problems);
            }
        }

        private static string Line(JToken token)
        {
            var info = (IJsonLineInfo)token;
            return info.HasLineInfo() ? $" (line {info.LineNumber})" : string.Empty;
        }

        private static string ToCamelCase(string name) =>
            string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);
    }
}
