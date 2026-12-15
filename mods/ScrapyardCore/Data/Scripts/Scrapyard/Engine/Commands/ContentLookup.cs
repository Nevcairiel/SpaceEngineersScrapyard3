using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Reports;

namespace Scrapyard.Engine.Commands
{
    /// <summary>Finds what an admin means by an id typed in a command.</summary>
    public static class ContentLookup
    {
        /// <summary>How many keys an error lists at most.</summary>
        private const int MostListed = 10;

        /// <summary>
        /// The key for an id as typed: "Mod/Id" as it is, or "Id" when exactly one mod has
        /// it. Null with an error that says what there is instead.
        /// </summary>
        /// <param name="kind">What the items are, for the error: "theme".</param>
        /// <param name="log">
        /// With <paramref name="logKind"/>: where to look why an id that is not there is
        /// not used (see <see cref="WhyUnused"/>). That is then the error.
        /// </param>
        public static string Key<T>(IDictionary<string, T> items, string typed, string kind, out string error, ContentLog log = null, string logKind = null)
        {
            string key = Find(items, typed, kind, out error, log, logKind);
            if (error != null) error = ReportText.Safe(error);
            return key;
        }

        private static string Find<T>(IDictionary<string, T> items, string typed, string kind, out string error, ContentLog log, string logKind)
        {
            error = null;
            bool full = typed.IndexOf(ContentIds.Separator) >= 0;

            // What can be typed, in a fixed order. A pool made from a slot's entries has no id of its own.
            var keys = new List<string>();
            foreach (string key in items.Keys)
            {
                if (!ContentIds.IsGenerated(key))
                    keys.Add(key);
            }

            keys.Sort(StringComparer.Ordinal);

            var found = new List<string>();
            var otherCase = new List<string>();
            foreach (string key in keys)
            {
                string candidate = full ? key : ContentIds.IdOf(key);
                if (candidate == typed)
                    found.Add(key);
                else if (string.Equals(candidate, typed, StringComparison.OrdinalIgnoreCase))
                    otherCase.Add(key);
            }

            if (found.Count == 1)
                return found[0];

            if (found.Count > 1)
            {
                error = found.Count + " mods have a " + kind + " '" + typed + "': write " + string.Join(" or ", found);
                return null;
            }

            error = log == null ? null : WhyUnused(log, typed, logKind);
            if (error != null)
            {
                error = "the " + kind + " " + error;
                return null;
            }

            error = "there is no " + kind + " '" + typed + "'";
            if (otherCase.Count > 0)
                error += ". Ids are told apart by case: there is " + string.Join(" and ", otherCase);
            else if (keys.Count == 0)
                error += ": no " + kind + " is loaded";
            else if (keys.Count <= MostListed)
                error += ". There are: " + string.Join(", ", keys);
            else
                error += ". There are " + keys.Count + ", among them: " + string.Join(", ", keys.GetRange(0, MostListed));
            return null;
        }

        /// <summary>
        /// For an id that nothing has: the first error the content log
        /// has about a definition of that kind with that id, when one was written and is
        /// not used. Null when the log has none.
        /// </summary>
        /// <param name="kind">The kind as the log names it, see <see cref="Kinds"/>.</param>
        public static string WhyUnused(ContentLog log, string typed, string kind)
        {
            // A mod's own definition first: an error about another mod's extension of it
            // is logged under the full key and that other mod.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (ContentMessage message in log.Messages)
                {
                    if (message.Severity != ContentSeverity.Error || message.Kind != kind || message.Id == null)
                        continue;
                    if (pass == 0 ? ContentIds.Key(message.Mod, message.Id) == typed : message.Id == typed)
                        return "'" + message.Id + "' of mod '" + message.Mod + "' is written but not used: " + ReportText.Safe(message.ReportText);
                }
            }

            return null;
        }
    }
}
