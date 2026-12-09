using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    // Conditions, loot rule sets, datapad sets and processing rule sets.
    public static partial class DefinitionBuilder
    {
        public const string LootKind = "LootRules";
        public const string DatapadKind = "DatapadSet";
        public const string ProcessingKind = "ProcessingRules";

        // False after an error. True with null conditions when the element isn't written; an
        // empty element gives conditions that always hold.
        private static bool Conditions(ConditionsXml xml, string which, Where at, ContentLog log, out ConditionSet conditions)
        {
            conditions = null;
            if (xml == null)
                return true;

            var result = new ConditionSet();
            if (xml.Atmosphere != null)
            {
                switch (xml.Atmosphere.Trim())
                {
                    case "Required":
                        result.Atmosphere = AtmosphereRule.Required;
                        break;
                    case "Forbidden":
                        result.Atmosphere = AtmosphereRule.Forbidden;
                        break;
                    case "Any":
                        result.Atmosphere = AtmosphereRule.Any;
                        break;
                    default:
                        log.Error(at.Mod, at.File, at.Kind, at.Id, which + "<Atmosphere>" + xml.Atmosphere + "</Atmosphere>: expected Required, Forbidden or Any");
                        return false;
                }
            }

            if (xml.Planets != null)
            {
                if (xml.Planets.Allowed != null)
                    result.AllowedPlanets.AddRange(ValueParser.IdList(xml.Planets.Allowed));
                if (xml.Planets.Blocked != null)
                    result.BlockedPlanets.AddRange(ValueParser.IdList(xml.Planets.Blocked));

                foreach (string planet in result.AllowedPlanets)
                {
                    if (result.BlockedPlanets.Contains(planet))
                        log.Warning(at.Mod, at.File, at.Kind, at.Id, which + "<Planets>: '" + planet + "' is both allowed and blocked; blocked wins, so it never appears there");
                }
            }

            conditions = result;
            return true;
        }

        private static void AddLootRules(ModContent content, LootRulesXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, LootKind, xml.Id);
            if (!ValueParser.Id(xml.Id, "Id", at, log))
            {
                content.RejectedWithoutId++;
                return;
            }

            if (HasUnknownName(content, file, path, "Rule"))
            {
                content.Reject(LootKind, xml.Id);
                return;
            }

            var set = new LootRuleSet { Id = xml.Id, Mod = content.Id, File = file };
            for (int i = 0; i < xml.Rules.Count; i++)
            {
                // A rule with an unknown name is left out; one in its <Datapads> costs the datapads only.
                string rulePath = path + "/Rule[" + i + "]";
                if (HasUnknownName(content, file, rulePath, "Datapads"))
                    continue;

                LootRule rule = LootRule(xml.Rules[i], "rule " + (i + 1) + ": ", at, log);
                if (rule == null)
                    continue;

                if (HasUnknownName(content, file, rulePath + "/Datapads[0]"))
                    rule.Datapads = null;
                set.Rules.Add(rule);
            }

            content.LootRuleSets.Add(set);
        }

        // Null, after an error, when the rule can't be used.
        private static LootRule LootRule(LootRuleXml xml, string which, Where at, ContentLog log)
        {
            var rule = new LootRule { Container = xml.Container };
            bool ok = true;

            if (string.IsNullOrEmpty(xml.Container))
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "needs a Container: the id of a container type definition");
                ok = false;
            }

            if (xml.Blocks.Count == 0)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "needs at least one <Block>, or it fills nothing");
                ok = false;
            }

            foreach (BlockXml block in xml.Blocks)
            {
                if (string.IsNullOrEmpty(block.Type))
                {
                    log.Error(at.Mod, at.File, at.Kind, at.Id, which + "a <Block> needs a Type, such as CargoContainer");
                    ok = false;
                    continue;
                }

                // Without Subtype, or with an empty one, every subtype matches.
                rule.Blocks.Add(new BlockMatch { Type = block.Type, Subtype = string.IsNullOrEmpty(block.Subtype) ? null : block.Subtype });
            }

            if (xml.Count != null && xml.Fraction != null)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "has both Count and Fraction; a rule fills a number of blocks or a share of them");
                ok = false;
            }
            else if (xml.Count != null)
            {
                IntRange count;
                if (ValueParser.Count(xml.Count, which + "Count", at, log, out count))
                    rule.Count = count;
                else
                    ok = false;
            }
            else if (xml.Fraction != null)
            {
                float fraction;
                if (ValueParser.Chance(xml.Fraction, which + "Fraction", at, log, out fraction))
                    rule.Fraction = fraction;
                else
                    ok = false;
            }
            else
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "needs a Count or a Fraction: how many of the matching blocks get filled");
                ok = false;
            }

            if (!ok)
                return null;

            // Wrong datapad settings cost the rule its datapads, not its loot.
            if (xml.Datapads != null)
                rule.Datapads = DatapadDrop(xml.Datapads, which + "<Datapads> ", at, log);

            return rule;
        }

        private static DatapadDrop DatapadDrop(DatapadsXml xml, string which, Where at, ContentLog log)
        {
            var drop = new DatapadDrop { From = xml.From };
            bool ok = true;

            if (xml.From == null)
            {
                log.Error(at.Mod, at.File, at.Kind, at.Id, which + "needs From: the id of a datapad set");
                ok = false;
            }
            else
            {
                ok &= ValueParser.Id(xml.From, which + "From", at, log);
            }

            if (xml.Chance != null)
                ok &= ValueParser.Chance(xml.Chance, which + "Chance", at, log, out drop.Chance);
            if (xml.Count != null)
                ok &= ValueParser.Count(xml.Count, which + "Count", at, log, out drop.Count);

            return ok ? drop : null;
        }

        private static void AddDatapadSet(ModContent content, DatapadSetXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, DatapadKind, xml.Id);
            if (!ValueParser.Id(xml.Id, "Id", at, log))
            {
                content.RejectedWithoutId++;
                return;
            }

            if (HasUnknownName(content, file, path, "Datapad"))
            {
                content.Reject(DatapadKind, xml.Id);
                return;
            }

            var set = new DatapadSet { Id = xml.Id, Mod = content.Id, File = file };
            for (int i = 0; i < xml.Datapads.Count; i++)
            {
                if (HasUnknownName(content, file, path + "/Datapad[" + i + "]"))
                    continue;

                DatapadXml datapad = xml.Datapads[i];
                string which = "datapad " + (i + 1) + (string.IsNullOrEmpty(datapad.Title) ? "" : " '" + datapad.Title + "'") + ": ";
                var entry = new DatapadEntry { Title = datapad.Title };
                bool ok = true;

                if (string.IsNullOrWhiteSpace(datapad.Title))
                {
                    log.Error(at.Mod, at.File, at.Kind, at.Id, which + "needs a Title: the datapad's name in the inventory");
                    ok = false;
                }

                string problem;
                if (!DatapadText.Clean(datapad.Body, out entry.Body, out problem))
                {
                    log.Error(at.Mod, at.File, at.Kind, at.Id, which + problem);
                    ok = false;
                }

                if (datapad.Weight != null)
                    ok &= ValueParser.Weight(datapad.Weight, which + "Weight", at, log, out entry.Weight);

                if (ok)
                    set.Entries.Add(entry);
            }

            content.DatapadSets.Add(set);
        }

        private static void AddProcessingRules(ModContent content, ProcessingRulesXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, ProcessingKind, xml.Id);
            if (!ValueParser.Id(xml.Id, "Id", at, log))
            {
                content.RejectedWithoutId++;
                return;
            }

            if (HasUnknownName(content, file, path, "RemoveBlocks"))
            {
                content.Reject(ProcessingKind, xml.Id);
                return;
            }

            var set = new ProcessingRuleSet { Id = xml.Id, Mod = content.Id, File = file };
            for (int i = 0; i < xml.RemoveBlocks.Count; i++)
            {
                if (HasUnknownName(content, file, path + "/RemoveBlocks[" + i + "]"))
                    continue;

                RemoveBlocksXml remove = xml.RemoveBlocks[i];
                var rule = new RemoveBlocksRule
                {
                    Name = string.IsNullOrEmpty(remove.Name) ? null : remove.Name,
                    Type = string.IsNullOrEmpty(remove.Type) ? null : remove.Type,
                    Subtype = string.IsNullOrEmpty(remove.Subtype) ? null : remove.Subtype,
                };

                if (rule.Name == null && rule.Type == null && rule.Subtype == null)
                {
                    log.Error(at.Mod, at.File, at.Kind, at.Id, "rule " + (i + 1) + ": <RemoveBlocks> needs a Name, a Type or a Subtype, or it would match every block");
                    continue;
                }

                set.Rules.Add(rule);
            }

            content.ProcessingRuleSets.Add(set);
        }

        // An id may be defined once per mod and kind. All definitions of a repeated id are
        // taken out: picking one would hide the mistake.
        // counts: which items define something; an extension doesn't, and a mod may write several.
        private static void RejectRepeated<T>(ModContent content, List<T> items, string kind, System.Func<T, string> id, System.Func<T, string> fileOf, ContentLog log,
            System.Func<T, bool> counts = null)
        {
            var groups = new Dictionary<string, List<T>>();
            foreach (T item in items)
            {
                if (counts == null || counts(item))
                    Group(groups, id(item)).Add(item);
            }

            foreach (var group in groups)
            {
                if (group.Value.Count < 2)
                    continue;

                var places = new List<string>();
                foreach (T item in group.Value)
                    places.Add(fileOf(item));

                log.Error(content.Id, places[0], kind, group.Key,
                    "defined " + group.Value.Count + " times in this mod: " + string.Join(", ", places) + ". None of them is used.");
                string repeated = group.Key;
                items.RemoveAll(item => (counts == null || counts(item)) && id(item) == repeated);
                content.Reject(kind, repeated);
            }
        }
    }
}
