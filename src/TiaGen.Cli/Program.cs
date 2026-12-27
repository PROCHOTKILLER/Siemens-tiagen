// [WARNINGS AND CONSEQUENCES]
// 1. Never add `using Siemens.*` in Program.cs!
// 2. Main() must NOT reference any types from TiaGen.Core, TiaGen.Openness, or Newtonsoft.Json directly,
//    so the embedded-assembly resolver is registered BEFORE the JIT loads those dependencies.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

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
            string explicitApiDir = ParseOption(args, "--tia-api-dir");
            int? explicitOrInferred = ParseOrInferTiaMajorVersion(args);
            int majorVersion = explicitOrInferred
                ?? TiaGen.Openness.Runtime.OpennessRegistryLocator.DetectDefaultMajorVersion(preferredFallback: 17);

            string publicApiDir = TiaGen.Openness.Runtime.OpennessRegistryLocator.ResolvePublicApiDirectory(majorVersion, explicitApiDir);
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
                    var requested = new AssemblyName(eventArgs.Name);
                    shortName = requested.Name;

                    // A satellite assembly has the same name in every language; its culture tells them apart.
                    if (shortName != null && shortName.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
                        shortName = requested.CultureInfo?.Name + "." + shortName;
                }
                catch (Exception ex) when (ex is IOException || ex is ArgumentException)
                {
                    // [ERROR HANDLING AND EDGE CASES] Not an assembly name: another resolver may still know it.
                    return null;
                }

                if (string.IsNullOrEmpty(shortName) || !EmbeddedResourceMap.TryGetValue(shortName, out string resourceName))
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

        private static string ParseOption(string[] args, string name)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        private static int? ParseOrInferTiaMajorVersion(string[] args)
        {
            if (args == null) return null;

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--tia", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(args[i + 1], out int parsed) &&
                    parsed >= 17 && parsed <= 20)
                {
                    return parsed;
                }
            }

            foreach (string arg in args)
            {
                if (string.IsNullOrWhiteSpace(arg) || arg.StartsWith("-")) continue;
                string ext = Path.GetExtension(arg);
                if (string.IsNullOrWhiteSpace(ext)) continue;

                string lower = ext.ToLowerInvariant();
                if (lower.StartsWith(".ap") || lower.StartsWith(".al") || lower.StartsWith(".zap"))
                {
                    string digits = lower.StartsWith(".zap") ? lower.Substring(4) : lower.Substring(3);
                    if (int.TryParse(digits, out int ver) && ver >= 17 && ver <= 20)
                        return ver;
                }
                else if (lower == ".json" && File.Exists(arg))
                {
                    // Lightweight peek for "majorVersion": 17..20 in manifest.json (no Newtonsoft.Json dependency)
                    try
                    {
                        string text = File.ReadAllText(arg, Encoding.UTF8);
                        Match m = Regex.Match(text, @"""majorVersion""\s*:\s*(1[7-9]|20)\b", RegexOptions.IgnoreCase);
                        if (m.Success && int.TryParse(m.Groups[1].Value, out int ver))
                            return ver;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        // The command itself reads the file again and reports the problem.
                    }
                }
            }

            return null;
        }
    }
}
