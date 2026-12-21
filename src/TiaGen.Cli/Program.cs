// IMPORTANT:
// 1. Never add `using Siemens.*` in Program.cs!
// 2. Main() must NOT reference any types from TiaGen.Core, TiaGen.Openness, or Newtonsoft.Json directly,
//    so the embedded-assembly resolver is registered BEFORE the JIT loads those dependencies.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace TiaGen.Cli
{
    public static class Program
    {
        private const string EmbeddedPrefix = "TiaGen.Embedded.";
        private static readonly object ResolverLock = new object();
        private static readonly Dictionary<string, Assembly> LoadedEmbedded =
            new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> EmbeddedResourceMap;

        [STAThread]
        public static int Main(string[] args)
        {
            RegisterEmbeddedAssemblyResolver();
            return BootstrapAndRun(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int BootstrapAndRun(string[] args)
        {
            int majorVersion = ParseTiaMajorVersion(args, defaultVersion: 17);
            string publicApiDir = TiaGen.Openness.Runtime.OpennessRegistryLocator.ResolvePublicApiDirectory(majorVersion);
            TiaGen.Openness.Runtime.OpennessAssemblyLoader.Register(publicApiDir);

            return RunCliHost(args, majorVersion);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunCliHost(string[] args, int majorVersion)
        {
            return CliApplication.Run(args, majorVersion);
        }

        private static void RegisterEmbeddedAssemblyResolver()
        {
            Assembly hostAssembly = typeof(Program).Assembly;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string resName in hostAssembly.GetManifestResourceNames())
            {
                if (resName.StartsWith(EmbeddedPrefix, StringComparison.OrdinalIgnoreCase) &&
                    resName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    string shortName = resName.Substring(
                        EmbeddedPrefix.Length,
                        resName.Length - EmbeddedPrefix.Length - 4);
                    map[shortName] = resName;
                }
            }

            EmbeddedResourceMap = map;

            if (map.Count == 0)
                return;

            AppDomain.CurrentDomain.AssemblyResolve += (sender, eventArgs) =>
            {
                if (string.IsNullOrEmpty(eventArgs?.Name))
                    return null;

                string shortName;
                try
                {
                    shortName = new AssemblyName(eventArgs.Name).Name;
                }
                catch
                {
                    return null;
                }

                if (string.IsNullOrEmpty(shortName) ||
                    shortName.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
                    return null;

                if (!EmbeddedResourceMap.TryGetValue(shortName, out string resourceName))
                    return null;

                lock (ResolverLock)
                {
                    if (LoadedEmbedded.TryGetValue(shortName, out Assembly cached))
                        return cached;

                    using (Stream stream = hostAssembly.GetManifestResourceStream(resourceName))
                    {
                        if (stream == null)
                            return null;

                        using (var ms = new MemoryStream())
                        {
                            stream.CopyTo(ms);
                            Assembly loaded = Assembly.Load(ms.ToArray());
                            LoadedEmbedded[shortName] = loaded;
                            return loaded;
                        }
                    }
                }
            };
        }

        private static int ParseTiaMajorVersion(string[] args, int defaultVersion)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--tia", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(args[i + 1], out int parsed))
                {
                    return parsed;
                }
            }
            return defaultVersion;
        }
    }
}
