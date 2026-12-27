using System.IO;
using System.Text;

namespace TiaGen.Core.IO
{
    /// <summary>
    /// Writes a complete file or leaves the previous one untouched.
    /// </summary>
    public static class AtomicFile
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static void WriteAllText(string path, string content)
        {
            string target = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            // [INTENT AND RATIONALE] Next to the target, so the final step is a rename on the same volume.
            string temporary = target + "." + Path.GetRandomFileName() + ".tmp";
            var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream)
                using (var writer = new StreamWriter(stream, Utf8NoBom))
                    writer.Write(content);

                if (File.Exists(target))
                    File.Replace(temporary, target, destinationBackupFileName: null);
                else
                    File.Move(temporary, target);
            }
            catch
            {
                File.Delete(temporary);
                throw;
            }
        }
    }
}
