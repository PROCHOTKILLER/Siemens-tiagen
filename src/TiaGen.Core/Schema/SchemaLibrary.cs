using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TiaGen.Core.Localization;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Schema
{
    /// <summary>
    /// JSON Schema Draft-07 definitions for manifests, declarative LAD blocks and apply patches.
    /// The files in <c>schemas/</c> are embedded in the assembly, so there is one copy of each schema
    /// and the portable build still carries them.
    /// </summary>
    public static class SchemaLibrary
    {
        private const string ResourcePrefix = "TiaGen.Core.Schema.";

        public static readonly IReadOnlyList<string> SupportedKinds = new[] { "manifest", "lad", "patch" };

        public static string GetSchemaJson(string kind)
        {
            string resourceName = ResourcePrefix + GetDefaultFileName(kind);
            using (var stream = typeof(SchemaLibrary).Assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException($"The schema '{resourceName}' is missing from this build.");
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return reader.ReadToEnd();
            }
        }

        public static string GetDefaultFileName(string kind)
        {
            string normalized = string.IsNullOrWhiteSpace(kind) ? "manifest" : kind.Trim().ToLowerInvariant();
            switch (normalized)
            {
                case "manifest": return "manifest.schema.json";
                case "lad": return "lad.schema.json";
                case "patch":
                case "apply-patch": return "apply-patch.schema.json";
                default:
                    throw new ArgumentException(TextFormat.Format(CoreText.Schema_UnknownKind, kind));
            }
        }
    }
}
