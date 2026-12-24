using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using TiaGen.Core.Apply;
using TiaGen.Core.Lad;
using TiaGen.Core.Manifest;
using TiaGen.Core.Schema;
using Xunit;

namespace TiaGen.Core.Tests
{
    /// <summary>Editors validate against the schemas, the tool against the models: both must describe the same format.</summary>
    public sealed class SchemaLibraryTests
    {
        private static readonly DefaultContractResolver Contracts = new DefaultContractResolver();

        [Fact]
        public void SchemaLibrary_Provides_Valid_Draft07_Schemas_For_Manifest_Lad_And_Patch()
        {
            foreach (string kind in SchemaLibrary.SupportedKinds)
            {
                JObject schema = Schema(kind);
                Assert.Equal("http://json-schema.org/draft-07/schema#", schema.Value<string>("$schema"));
                Assert.Equal("object", schema.Value<string>("type"));
                Assert.NotNull(schema["properties"]);
            }

            Assert.Equal("manifest.schema.json", SchemaLibrary.GetDefaultFileName("manifest"));
            Assert.Equal("lad.schema.json", SchemaLibrary.GetDefaultFileName("lad"));
            Assert.Equal("apply-patch.schema.json", SchemaLibrary.GetDefaultFileName("patch"));
            Assert.Throws<ArgumentException>(() => SchemaLibrary.GetSchemaJson("unknown"));
        }

        [Theory]
        [InlineData("manifest", typeof(ProjectManifest))]
        [InlineData("lad", typeof(LadBlockSpec))]
        [InlineData("patch", typeof(ApplyPatchDocument))]
        public void Every_Schema_Property_Exists_In_The_Model(string kind, Type model)
        {
            var problems = new List<string>();
            Compare(Schema(kind), Schema(kind), model, kind, new HashSet<string>(), problems);
            Assert.Empty(problems);
        }

        [Fact]
        public void Lad_Schema_Lists_The_Operations_The_Validator_Accepts()
        {
            JObject schema = Schema("lad");
            var spec = new LadBlockSpec { BlockType = "FC", Name = "FC_Test" };
            spec.Networks.Add(new LadNetworkSpec
            {
                Logic = new LadLogicNode { Op = "bogus" },
                Outputs = { new LadOutputNode { Op = "bogus" } }
            });

            var issues = LadValidator.Validate(spec);
            Assert.Equal(AllowedValues(issues.Single(i => i.Code == "LAD_LOGIC_OP").Message), Operations(schema, "logicNode"));
            Assert.Equal(AllowedValues(issues.Single(i => i.Code == "LAD_OUTPUT_OP").Message), Operations(schema, "outputNode"));
        }

        [Fact]
        public void Example_Lad_Blocks_And_Manifests_Match_Their_Schemas()
        {
            string examples = Path.Combine(RepositoryFiles.Root, "examples");
            CheckFiles(Directory.GetFiles(examples, "*.lad.json", SearchOption.AllDirectories), "lad");
            CheckFiles(Directory.GetFiles(examples, "*manifest.json", SearchOption.AllDirectories), "manifest");
        }

        private static void CheckFiles(string[] files, string kind)
        {
            Assert.NotEmpty(files);
            JObject schema = Schema(kind);
            var problems = files.SelectMany(f => JsonSchemaChecker.Check(schema, JObject.Parse(File.ReadAllText(f)))
                .Select(p => $"{Path.GetFileName(f)}: {p}"));
            Assert.Empty(problems);
        }

        private static void Compare(JObject root, JObject reference, Type type, string path, HashSet<string> visited, List<string> problems)
        {
            JObject schema = JsonSchemaChecker.Resolve(root, reference);
            JsonContract contract = Contracts.ResolveContract(type);
            if (contract is JsonArrayContract array)
            {
                if (schema["items"] is JObject items) Compare(root, items, array.CollectionItemType, path + "[]", visited, problems);
                return;
            }
            if (!(contract is JsonObjectContract model) || !(schema["properties"] is JObject properties)) return;
            if (!visited.Add(schema.Path + "|" + type.FullName)) return;

            foreach (JProperty property in properties.Properties().Where(p => !p.Name.StartsWith("$", StringComparison.Ordinal)))
            {
                JsonProperty known = model.Properties.GetClosestMatchProperty(property.Name);
                if (known == null)
                    problems.Add($"{path}.{property.Name}: in the schema, not in {type.Name}");
                else
                    Compare(root, (JObject)property.Value, known.PropertyType, $"{path}.{property.Name}", visited, problems);
            }

            // Where the schema forbids other properties, it must list all of them.
            if (schema["additionalProperties"]?.Type != JTokenType.Boolean) return;
            foreach (JsonProperty known in model.Properties.Where(p => p.Writable && !p.Ignored))
            {
                if (!properties.Properties().Any(p => string.Equals(p.Name, known.PropertyName, StringComparison.OrdinalIgnoreCase)))
                    problems.Add($"{path}.{known.PropertyName}: in {type.Name}, not in the schema");
            }
        }

        private static JObject Schema(string kind) => JObject.Parse(SchemaLibrary.GetSchemaJson(kind));

        private static IEnumerable<string> Operations(JObject schema, string node) =>
            schema["definitions"][node]["properties"]["op"]["enum"].Values<string>().OrderBy(v => v, StringComparer.Ordinal);

        private static IEnumerable<string> AllowedValues(string message) =>
            Regex.Match(message, @"Allowed: (.*)\.$").Groups[1].Value.Split(", ").OrderBy(v => v, StringComparer.Ordinal);
    }
}
