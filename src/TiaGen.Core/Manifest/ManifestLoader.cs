using System;
using System.IO;
using Newtonsoft.Json;

namespace TiaGen.Core.Manifest
{
    public static class ManifestLoader
    {
        private static readonly JsonSerializerSettings SerializerSettings = new JsonSerializerSettings
        {
            ObjectCreationHandling = ObjectCreationHandling.Replace
        };

        public static ProjectManifest LoadFromFile(string manifestPath, out string manifestDirectory)
        {
            if (string.IsNullOrWhiteSpace(manifestPath))
                throw new ArgumentException("Manifest path is required.", nameof(manifestPath));

            string fullPath = Path.GetFullPath(manifestPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("Manifest file not found.", fullPath);

            manifestDirectory = Path.GetDirectoryName(fullPath);
            string json = File.ReadAllText(fullPath);
            var manifest = JsonConvert.DeserializeObject<ProjectManifest>(json, SerializerSettings);
            if (manifest == null)
                throw new InvalidDataException("Manifest deserialized to null.");

            return manifest;
        }
    }
}
