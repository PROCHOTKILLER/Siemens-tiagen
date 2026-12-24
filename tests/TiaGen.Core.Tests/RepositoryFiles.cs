using System;
using System.IO;

namespace TiaGen.Core.Tests
{
    internal static class RepositoryFiles
    {
        /// <summary>Folder with <c>TiaGen.sln</c>.</summary>
        public static readonly string Root = FindRoot();

        private static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "TiaGen.sln")))
                    return dir.FullName;
            }
            throw new DirectoryNotFoundException("TiaGen.sln not found above " + AppContext.BaseDirectory);
        }
    }
}
