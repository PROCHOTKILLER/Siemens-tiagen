using System.Reflection;

namespace TiaGen.Core.Runtime
{
    /// <summary>Version of the tool, set once in Directory.Build.props.</summary>
    public static class ToolVersion
    {
        public static string Current { get; } = Read();

        private static string Read()
        {
            Assembly assembly = typeof(ToolVersion).Assembly;
            string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version.ToString(3);

            // [ERROR HANDLING AND EDGE CASES] The SDK may append "+<commit>".
            int plus = version.IndexOf('+');
            return plus < 0 ? version : version.Substring(0, plus);
        }
    }
}
