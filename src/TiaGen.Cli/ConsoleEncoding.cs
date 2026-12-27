using System;
using System.IO;
using System.Security;
using System.Text;

namespace TiaGen.Cli
{
    /// <summary>Lets the console window show German and Polish letters whatever its code page is.</summary>
    /// <remarks>
    /// [WARNINGS AND CONSEQUENCES] Redirected output keeps the code page of the console: PowerShell decodes it with that
    /// code page, so a change here would garble the text that scripts read.
    /// </remarks>
    internal sealed class ConsoleEncoding : IDisposable
    {
        private readonly Encoding _previous;

        private ConsoleEncoding(Encoding previous)
        {
            _previous = previous;
        }

        public static ConsoleEncoding UseUtf8ForScreen()
        {
            if (Console.IsOutputRedirected) return new ConsoleEncoding(null);
            Encoding previous = Console.OutputEncoding;
            return new ConsoleEncoding(TrySet(new UTF8Encoding(false)) ? previous : null);
        }

        // The code page belongs to the console window and would outlive this process.
        public void Dispose()
        {
            if (_previous != null) TrySet(_previous);
        }

        private static bool TrySet(Encoding encoding)
        {
            try
            {
                Console.OutputEncoding = encoding;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is SecurityException)
            {
                // [ERROR HANDLING AND EDGE CASES] No console window: the output works, only its code page cannot change.
                return false;
            }
        }
    }
}
