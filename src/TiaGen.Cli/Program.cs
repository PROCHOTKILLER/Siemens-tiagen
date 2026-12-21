// IMPORTANT: Never add `using Siemens.*` in Program.cs!
// AssemblyResolve must be registered BEFORE the JIT compiles any method referencing Siemens.Engineering types.

using System;
using System.Runtime.CompilerServices;
using TiaGen.Openness.Runtime;

namespace TiaGen.Cli
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            int majorVersion = ParseTiaMajorVersion(args, defaultVersion: 17);
            string publicApiDir = OpennessRegistryLocator.ResolvePublicApiDirectory(majorVersion);
            OpennessAssemblyLoader.Register(publicApiDir);

            return RunCliHost(args, majorVersion);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunCliHost(string[] args, int majorVersion)
        {
            return CliApplication.Run(args, majorVersion);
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
