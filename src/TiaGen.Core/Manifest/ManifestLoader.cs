using System;
using System.IO;
using TiaGen.Core.Json;
using TiaGen.Core.Resources;

namespace TiaGen.Core.Manifest
{
    public static class ManifestLoader
    {
        public static ProjectManifest LoadFromFile(string manifestPath, out string manifestDirectory)
        {
            if (string.IsNullOrWhiteSpace(manifestPath))
                throw new ArgumentException(CoreText.Manifest_PathRequired, nameof(manifestPath));

            string fullPath = Path.GetFullPath(manifestPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException(CoreText.Manifest_FileNotFound, fullPath);

            manifestDirectory = Path.GetDirectoryName(fullPath);
            return StrictJson.Deserialize<ProjectManifest>(File.ReadAllText(fullPath), Path.GetFileName(fullPath));
        }
    }
}
