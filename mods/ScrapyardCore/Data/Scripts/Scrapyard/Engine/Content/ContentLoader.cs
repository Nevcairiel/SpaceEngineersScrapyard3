using System;
using System.Collections.Generic;

namespace Scrapyard.Engine.Content
{
    /// <summary>Loads the content of all mods: read, build, fill in values, merge, validate.</summary>
    public static class ContentLoader
    {
        public const string EngineName = "Scrapyard";
        public const string ModKind = "Mod";

        /// <summary>
        /// Never throws. A mod that fails unexpectedly gives one error and is left out; a
        /// failure outside a single mod gives one error and an empty registry.
        /// </summary>
        public static ContentRegistry Load(IContentFiles files)
        {
            var log = new ContentLog();
            try
            {
                var mods = new List<ModContent>();
                var byId = new Dictionary<string, ModContent>();
                var firstWithId = new Dictionary<string, ContentMod>();
                int leftOut = 0;

                foreach (ContentMod mod in files.Mods)
                {
                    try
                    {
                        // What reading has to say is held back until the mod is known to be
                        // used: of two mods with one id the first is, and messages about
                        // the second's files, under the first's id, would only mislead.
                        var whileReading = new ContentLog();
                        ModFiles read = ContentFileReader.Read(files, mod, whileReading);

                        ContentMod first;
                        if (read != null && firstWithId.TryGetValue(read.Id, out first))
                        {
                            log.Error(read.Id, ContentFileReader.ManifestPath, ModKind, read.Id,
                                "the mod '" + mod.Name + "' has the same manifest Id as the mod '" + first.Name + "', which is loaded before it. Its content is not used; give it an Id of its own");
                            continue;
                        }

                        log.Add(whileReading);
                        if (read == null)
                            continue;
                        firstWithId[read.Id] = mod;

                        ModContent content = DefinitionBuilder.Build(read, log);
                        if (content == null)
                        {
                            // Known by its id, so that a reference to it can say what happened.
                            byId[read.Id] = null;
                            leftOut++;
                            continue;
                        }

                        mods.Add(content);
                        byId[content.Id] = content;
                    }
                    catch (Exception e)
                    {
                        log.Error(mod == null ? EngineName : mod.Name, null, null, null, "this mod's content is not used, because reading it failed unexpectedly: " + e);
                    }
                }

                var resolved = new List<ModContent>();
                foreach (ModContent content in mods)
                {
                    try
                    {
                        ValueResolver.Resolve(content, byId, log);
                        resolved.Add(content);
                    }
                    catch (Exception e)
                    {
                        byId[content.Id] = null;
                        leftOut++;
                        log.Error(content.Id, null, null, null, "this mod's content is not used, because working it out failed unexpectedly: " + e);
                    }
                }

                ContentRegistry registry = RegistryMerger.Merge(resolved, log);
                registry.ModsLeftOut = leftOut;
                foreach (var known in byId)
                {
                    if (known.Value == null)
                        registry.LeftOutIds.Add(known.Key);
                }
                ContentValidator.Run(registry);
                return registry;
            }
            catch (Exception e)
            {
                log.Error(EngineName, null, null, null, "no content is used, because loading it failed unexpectedly: " + e);
                return new ContentRegistry(log);
            }
        }
    }
}
