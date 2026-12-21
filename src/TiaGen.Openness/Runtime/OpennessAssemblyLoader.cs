using System;
using System.IO;
using System.Reflection;

namespace TiaGen.Openness.Runtime
{
    public static class OpennessAssemblyLoader
    {
        private static string _publicApiDir;
        private static bool _registered;

        public static void Register(string publicApiDirectory)
        {
            _publicApiDir = publicApiDirectory;
            if (_registered) return;
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
            _registered = true;
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            if (string.IsNullOrWhiteSpace(_publicApiDir)) return null;
            int comma = args.Name.IndexOf(',');
            string shortName = comma >= 0 ? args.Name.Substring(0, comma) : args.Name;
            if (!shortName.StartsWith("Siemens.Engineering", StringComparison.OrdinalIgnoreCase))
                return null;

            string candidate = Path.GetFullPath(Path.Combine(_publicApiDir, shortName + ".dll"));
            return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
        }
    }
}
