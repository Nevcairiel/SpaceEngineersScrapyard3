using System;
using System.Collections.Generic;
using Scrapyard.Engine.Prefabs;

namespace Scrapyard.Engine.Content
{
    /// <summary>Loads the content of all mods: read, build, fill in values, merge, validate.</summary>
    public static class ContentLoader
    {
        public const string EngineName = "Scrapyard";

        /// <summary>
        /// Never throws. A mod that fails unexpectedly gives one error and is left out; a
        /// failure outside a single mod gives one error and an empty registry.
        /// </summary>
        public static ContentRegistry Load(IContentFiles files, IGameData game, float staticBurial = ContentValidator.StaticBurial)
        {
            var log = new ContentLog();
            var order = new List<ContentRegistry.LoadEntry>();
            try
            {
                var mods = new List<ModContent>();

                // Every mod with a manifest id. One whose content is left out stays null,
                // so that a reference to it can say what happened.
                var byId = new Dictionary<string, ModContent>();
                var firstWithId = new Dictionary<string, ContentMod>();

                // Mods that are left out and have no id of their own to be known by.
                int leftOutWithoutId = 0;

                foreach (ContentMod mod in files.Mods)
                {
                    string id = null;
                    var entry = new ContentRegistry.LoadEntry();
                    try
                    {
                        // What reading has to say is held back until the mod is known to be
                        // used: of two mods with one id the first is, and messages about
                        // the second's files would only mislead.
                        var whileReading = new ContentLog();
                        ModFiles read = ContentFileReader.Read(files, mod, whileReading);
                        if (read == null)
                            continue;

                        entry.Name = mod.Name;
                        entry.Id = read.Id;
                        order.Add(entry);

                        // Said under the mod's name: the id is the first mod's, which has done nothing wrong.
                        ContentMod first;
                        if (read.Id != null && firstWithId.TryGetValue(read.Id, out first))
                        {
                            leftOutWithoutId++;
                            log.Error(mod.Name, ContentFileReader.ManifestPath, Kinds.Mod, read.Id,
                                "this mod has the same manifest Id as the mod '" + first.Name + "', which is loaded before it. Its content is not used; give it an Id of its own");
                            continue;
                        }

                        log.Add(whileReading);
                        if (read.Id == null)
                        {
                            leftOutWithoutId++;
                            continue;
                        }

                        id = read.Id;
                        firstWithId[id] = mod;
                        byId[id] = null;
                        if (read.Unusable)
                            continue;

                        ModContent content = DefinitionBuilder.Build(read, log);
                        if (content == null)
                            continue;

                        entry.Accepted = content;
                        mods.Add(content);
                        byId[id] = content;
                    }
                    catch (Exception e)
                    {
                        if (!order.Contains(entry))
                        {
                            entry.Name = mod?.Name;
                            order.Add(entry);
                        }
                        if (id == null)
                            leftOutWithoutId++;
                        log.Error(id ?? (mod == null ? EngineName : mod.Name), null, null, null, "this mod's content is not used, because reading it failed unexpectedly: " + e).Explanation = "Could not load content. Check the server log.";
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
                        log.Error(content.Id, null, null, null, "this mod's content is not used, because working it out failed unexpectedly: " + e).Explanation = "Could not load content. Check the server log.";
                    }
                }

                ContentRegistry registry = RegistryMerger.Merge(resolved, log, byId);
                registry.LoadOrder.AddRange(order);
                registry.LeftOutWithoutId = leftOutWithoutId;
                ContentValidator.Run(registry, game, staticBurial);
                return registry;
            }
            catch (Exception e)
            {
                log.Error(EngineName, null, null, null, "no content is used, because loading it failed unexpectedly: " + e).Explanation = "Could not load content. Check the server log.";
                var failed = new ContentRegistry(log);
                failed.LoadOrder.AddRange(order);
                return failed;
            }
        }
    }
}
