using System.Globalization;
using System.Runtime.CompilerServices;

namespace TiaGen.Core.Tests
{
    /// <summary>Pins the UI culture of the whole test assembly to English.</summary>
    /// <remarks>
    /// [INTENT AND RATIONALE] Tests that check message text must not depend on the language of the machine.
    /// A module initializer runs before any test and before any resource lookup.
    /// </remarks>
    internal static class CultureSetup
    {
        [ModuleInitializer]
        internal static void PinEnglishUiCulture()
        {
            CultureInfo english = CultureInfo.GetCultureInfo("en");
            CultureInfo.CurrentUICulture = english;
            CultureInfo.DefaultThreadCurrentUICulture = english;
        }
    }
}
