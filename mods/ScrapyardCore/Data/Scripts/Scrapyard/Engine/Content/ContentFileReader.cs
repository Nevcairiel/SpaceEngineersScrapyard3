using System.Collections.Generic;
using System.Text.RegularExpressions;
using System;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    /// <summary>One mod's content files, read but not yet interpreted.</summary>
    public sealed class ModFiles
    {
        /// <summary>The manifest's Id: the mod's name in messages and in references from other mods.</summary>
        public string Id;

        /// <summary>
        /// The manifest can't be used, which an error has said; nothing of the mod is read.
        /// The Id is still set when the manifest got as far as stating a usable one.
        /// </summary>
        public bool Unusable;

        public ManifestXml Manifest;

        /// <summary>Path and content of every file that was read. The manifest is the first.</summary>
        public List<KeyValuePair<string, ContentXml>> Files = new List<KeyValuePair<string, ContentXml>>();

        /// <summary>
        /// Per file, the paths to leave out after the schema scan (see
        /// <see cref="UnknownNameScan"/>). For Signal only a duplicate marks its path.
        /// </summary>
        public Dictionary<string, HashSet<string>> UnknownNames = new Dictionary<string, HashSet<string>>();
    }

    /// <summary>Reads a mod's manifest and the content files it lists.</summary>
    public static class ContentFileReader
    {
        public const string ManifestPath = "Scrapyard/Manifest.xml";
        public const string SchemaVersion = "1";

        private static readonly Regex NotAnElement = new Regex(@"<!--.*?-->|<\?.*?\?>|<![^>]*>", RegexOptions.Singleline);
        private static readonly Regex FirstElement = new Regex(@"<([\w:.\-]+)");
        private static readonly Regex LineInMessage = new Regex(@"\((\d+), \d+\)");

        /// <summary>
        /// Null when the mod has no manifest, which is no mistake and gives no message. A
        /// manifest that can't be used gives one error and a result marked Unusable. A listed
        /// file that can't be used gives an error and is left out; the rest of the mod still loads.
        /// </summary>
        public static ModFiles Read(IContentFiles files, ContentMod mod, ContentLog log)
        {
            try
            {
                if (!files.Exists(mod, ManifestPath))
                    return null;
            }
            catch (Exception e)
            {
                log.Error(mod.Name, ManifestPath, null, null, "can't be looked up: " + e.Message).Explanation = "Could not load content. Check the server log.";
                return new ModFiles { Unusable = true };
            }

            string text;
            var manifest = ReadFile<ManifestXml>(files, mod, mod.Name, ManifestPath, ContentRules.Manifest, log, out text);
            if (manifest == null)
                return new ModFiles { Unusable = true };

            // Establish the name first, but let the scan report typos before the field diagnostics.
            string id, reason;
            bool hasId = Fields.ModId.Parse(manifest.Id, out id, out reason);
            var at = new Where(id ?? mod.Name, ManifestPath, null, null);
            HashSet<string> unknown = UnknownNameScan.Run(text, at.Mod, ManifestPath, log);
            if (!hasId)
            {
                Fields.ModId.Report(manifest.Id, at, log, "", reason);
                return new ModFiles { Unusable = true };
            }

            string version;
            if (!Fields.Version.TryRead(manifest.SchemaVersion, at, log, out version))
                return new ModFiles { Id = id, Unusable = true };

            var result = new ModFiles { Id = manifest.Id, Manifest = manifest };
            result.Files.Add(new KeyValuePair<string, ContentXml>(ManifestPath, manifest));
            result.UnknownNames[ManifestPath] = unknown;

            var seen = new HashSet<string> { Key(ManifestPath) };
            for (int i = 0; i < manifest.Files.Count; i++)
            {
                // As for anything else with a name the schema doesn't have; the scan has said so.
                if (unknown.Contains("File[" + i + "]"))
                    continue;

                string path;
                if (!Fields.File.TryRead(manifest.Files[i], at, log, out path)) continue;

                if (!seen.Add(Key(path)))
                {
                    log.Warning(manifest.Id, ManifestPath, null, null,
                        Key(path) == Key(ManifestPath) ? "<File>" + path + "</File> is the manifest itself" : "<File>" + path + "</File> is listed twice; it is read once");
                    continue;
                }

                if (LeavesTheMod(path))
                {
                    log.Error(manifest.Id, path, null, null, "a content file must be inside the mod's folder; write the path from the mod's root, such as Scrapyard/Themes.xml");
                    continue;
                }

                bool exists;
                try
                {
                    exists = files.Exists(mod, path);
                }
                catch (Exception e)
                {
                    log.Error(manifest.Id, path, null, null, "can't be looked up: " + e.Message).Explanation = "Could not load content. Check the server log.";
                    continue;
                }

                if (!exists)
                {
                    log.Error(manifest.Id, path, null, null, "the file is listed in the manifest but not found in the mod. Write the path from the mod's root, such as Scrapyard/Loot.xml (files under Data/Scripts can't be read)");
                    continue;
                }

                var content = ReadFile<ContentXml>(files, mod, manifest.Id, path, ContentRules.Content, log, out text);
                if (content == null)
                    continue;

                result.UnknownNames[path] = UnknownNameScan.Run(text, manifest.Id, path, log);
                result.Files.Add(new KeyValuePair<string, ContentXml>(path, content));
            }

            return result;
        }

        // Null, after one error, when the file can't be read as the expected kind.
        private static T ReadFile<T>(IContentFiles files, ContentMod mod, string modName, string path, string root, ContentLog log, out string text)
            where T : class
        {
            text = null;
            try
            {
                text = files.Read(mod, path);
            }
            catch (Exception e)
            {
                log.Error(modName, path, null, null, "can't be read: " + e.Message).Explanation = "Could not load content. Check the server log.";
                return null;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                log.Error(modName, path, null, null, "the file is empty");
                return null;
            }

            // Asked first: the serializer's own message for a wrong root is hard to read.
            string found = RootName(text);
            if (found != root)
            {
                log.Error(modName, path, null, null,
                    "expected <" + root + "> as the outermost element, found " + (found == null ? "none" : "<" + found + ">"));
                return null;
            }

            try
            {
                T result = files.FromXml<T>(text);
                if (result == null)
                    log.Error(modName, path, null, null, "the file is empty");
                return result;
            }
            catch (Exception e)
            {
                string message = e.Message + (e.InnerException != null ? " " + e.InnerException.Message : "");
                Match line = LineInMessage.Match(e.Message);
                log.Error(modName, path, null, null, "not valid XML: " + message, line.Success ? int.Parse(line.Groups[1].Value) : 0).Explanation = "Could not load content. Check the server log.";
                return null;
            }
        }

        internal static string RootName(string xml)
        {
            Match match = FirstElement.Match(NotAnElement.Replace(xml, ""));
            return match.Success ? match.Groups[1].Value : null;
        }

        // The game refuses such paths as well; said here so the message is about the path.
        internal static bool LeavesTheMod(string path)
        {
            if (path.IndexOf(':') >= 0 || path[0] == '/' || path[0] == '\\')
                return true;
            foreach (string part in path.Split('/', '\\'))
            {
                if (part == "..")
                    return true;
            }
            return false;
        }

        // Windows paths: one file, however its path is written.
        private static string Key(string path)
        {
            var parts = new List<string>();
            foreach (string part in path.Replace('\\', '/').ToLowerInvariant().Split('/'))
            {
                if (part.Length > 0 && part != ".")
                    parts.Add(part);
            }
            return string.Join("/", parts);
        }
    }
}
