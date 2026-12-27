using System;
using System.IO;
using System.Linq;
using System.Text;

namespace TiaGen.Core.IO
{
    /// <summary>A private temporary directory that is deleted on dispose.</summary>
    public sealed class TempDirectory : IDisposable
    {
        private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

        public TempDirectory(string purpose)
        {
            FullPath = Path.Combine(Path.GetTempPath(), $"tiagen-{purpose}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(FullPath);
        }

        public string FullPath { get; }

        /// <summary>Writes an XML file; characters that are not allowed in file names become '_'.</summary>
        public string WriteXml(string name, string content)
        {
            string safeName = string.Concat((name ?? "item").Select(c => InvalidFileNameChars.Contains(c) ? '_' : c));
            string file = Path.Combine(FullPath, safeName + ".xml");
            File.WriteAllText(file, content, new UTF8Encoding(false));
            return file;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(FullPath, recursive: true);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // [ERROR HANDLING AND EDGE CASES] TIA Portal may still hold a file; leftovers in the temp folder must not fail a finished import.
            }
        }
    }
}
