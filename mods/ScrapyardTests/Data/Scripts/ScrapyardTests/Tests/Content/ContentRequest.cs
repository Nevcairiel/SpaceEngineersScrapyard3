using System;
using System.Collections.Generic;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// What <c>tools\Check-Content.ps1</c> asks the testing mod to check, from the file it
    /// writes into the mod's local storage: one line "key=value" for each setting.
    /// </summary>
    public sealed class ContentRequest
    {
        public const string FileName = "ScrapyardTestContent.txt";

        public const string Load = "load", Measure = "measure", Places = "places", Pieces = "pieces", Themes = "themes", Clusters = "clusters";

        /// <summary>No checks, so only a request that names one gets it. Each saves the world, so one request can't have both.</summary>
        public const string Rows = "rows", Tour = "tour";

        private ContentRequest()
        {
            Only = new HashSet<string>();
            Steps = new HashSet<string>();
        }

        /// <summary>The manifest id of the content mod to check.</summary>
        public string Mod { get; private set; }

        /// <summary>The ids of the structures and themes to place and spawn. Empty: all of the mod's.</summary>
        public HashSet<string> Only { get; private set; }

        /// <summary>The steps to run. The content load is always checked: the others rest on it.</summary>
        public HashSet<string> Steps { get; private set; }

        /// <summary>Whether the structure or theme with this id is to be placed and spawned.</summary>
        public bool Wants(string id)
        {
            return Only.Count == 0 || Only.Contains(id);
        }

        /// <summary>Reads the request. Throws for a key or step it does not know, a key written twice and a request without a mod.</summary>
        public static ContentRequest Parse(string text)
        {
            var values = new Dictionary<string, string>();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0)
                    continue;

                int at = line.IndexOf('=');
                string key = at < 0 ? null : line.Substring(0, at);
                if (key != "Mod" && key != "Only" && key != "Steps")
                    throw new ArgumentException("the content request has a line that is no setting: '" + (key ?? line) + "'");
                if (values.ContainsKey(key))
                    throw new ArgumentException("the content request has " + key + " twice");
                values[key] = line.Substring(at + 1);
            }

            var request = new ContentRequest();
            string value;
            if (!values.TryGetValue("Mod", out value) || value.Length == 0)
                throw new ArgumentException("the content request has no Mod");
            request.Mod = value;

            if (values.TryGetValue("Only", out value) && value.Length > 0)
                request.Only.UnionWith(value.Split(','));

            var checks = new[] { Load, Measure, Places, Pieces, Themes, Clusters };
            foreach (string step in values.TryGetValue("Steps", out value) ? value.Split(',') : checks)
            {
                if (step != Rows && step != Tour && Array.IndexOf(checks, step) < 0)
                    throw new ArgumentException("the content request has a step that is not known: '" + step + "'");
                request.Steps.Add(step);
            }

            if (request.Steps.Contains(Rows) && request.Steps.Contains(Tour))
                throw new ArgumentException("the content request has both rows and tour, and each needs a world of its own");

            return request;
        }
    }
}
