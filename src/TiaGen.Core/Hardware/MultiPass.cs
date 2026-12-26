using System;
using System.Collections.Generic;

namespace TiaGen.Core.Hardware
{
    /// <summary>
    /// Writes settings that depend on each other: an attribute may become writable only after another one
    /// was set, so failed writes are retried while the previous pass made progress.
    /// </summary>
    public static class MultiPass
    {
        public const int DefaultMaxPasses = 3;

        /// <param name="items">Settings in the order in which they are first tried.</param>
        /// <param name="apply">Writes one setting; returns null on success, otherwise the reason.</param>
        /// <param name="maxPasses">Upper limit of passes.</param>
        /// <returns>The settings that could not be written, with the last reason.</returns>
        public static List<KeyValuePair<T, string>> Run<T>(IEnumerable<T> items, Func<T, string> apply, int maxPasses = DefaultMaxPasses)
        {
            var pending = new List<KeyValuePair<T, string>>();
            foreach (var item in items)
                pending.Add(new KeyValuePair<T, string>(item, null));

            for (int pass = 0; pass < maxPasses && pending.Count > 0; pass++)
            {
                var failed = new List<KeyValuePair<T, string>>();
                foreach (var entry in pending)
                {
                    string error = apply(entry.Key);
                    if (error != null) failed.Add(new KeyValuePair<T, string>(entry.Key, error));
                }

                bool progress = failed.Count < pending.Count;
                pending = failed;
                if (!progress) break;
            }
            return pending;
        }
    }
}
