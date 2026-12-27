namespace TiaGen.Core.Runtime
{
    /// <summary>Interprets the <c>Release</c> number that .NET Framework 4.5 and newer write to the Windows registry.</summary>
    public static class DotNetFrameworkRelease
    {
        /// <summary>Lowest number of .NET Framework 4.8, the version tiagen is built for.</summary>
        public const int Minimum = 528040;

        /// <summary>False also for a missing number: only versions older than 4.5 do not write it.</summary>
        public static bool IsSupported(int? release) => release >= Minimum;

        /// <summary>
        /// Returns the version name, e.g. "4.7.2". Windows versions use different numbers, so ranges are compared.
        /// The result is a JSON value of <c>doctor</c>, so it is never translated.
        /// </summary>
        public static string Describe(int? release)
        {
            if (release >= 533320) return "4.8.1";
            if (release >= Minimum) return "4.8";
            if (release >= 461808) return "4.7.2";
            if (release >= 461308) return "4.7.1";
            if (release >= 460798) return "4.7";
            if (release >= 394802) return "4.6.2";
            if (release >= 394254) return "4.6.1";
            if (release >= 393295) return "4.6";
            if (release >= 379893) return "4.5.2";
            if (release >= 378675) return "4.5.1";
            if (release >= 378389) return "4.5";
            return "older than 4.5";
        }
    }
}
