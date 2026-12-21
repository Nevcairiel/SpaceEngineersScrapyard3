using System.Collections.Generic;
using System.Text;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Content.Xml;

namespace Scrapyard.Engine.Content
{
    // Conditions, loot rule sets, datapad sets and processing rule sets.
    public static partial class DefinitionBuilder
    {
        // False after an error. True with null conditions when the element isn't written; an
        // empty element gives conditions that always hold.
        private static bool Conditions(ConditionsXml xml, string which, Where at, ContentLog log, out ConditionSet conditions)
        {
            conditions = null;
            if (xml == null)
                return true;

            var result = new ConditionSet();
            if (xml.Atmosphere != null && !Fields.Atmosphere.TryRead(xml.Atmosphere, at, log, out result.Atmosphere, which))
                return false;

            if (xml.Planets != null)
            {
                if (xml.Planets.Allowed != null)
                    result.AllowedPlanets.AddRange(ValueParser.IdList(xml.Planets.Allowed));
                if (xml.Planets.Blocked != null)
                    result.BlockedPlanets.AddRange(ValueParser.IdList(xml.Planets.Blocked));

                // When every allowed planet is blocked, that is said once, for all of them (ContentValidator).
                bool allBlocked = result.AllowedPlanets.TrueForAll(result.BlockedPlanets.Contains);
                foreach (string planet in result.AllowedPlanets)
                {
                    if (!allBlocked && result.BlockedPlanets.Contains(planet))
                        log.Warning(at, which + "<Planets>: '" + planet + "' is both allowed and blocked; blocked wins, so it never appears there");
                }
            }

            conditions = result;
            return true;
        }

        private static void AddLootRules(ModContent content, LootRulesXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.LootRules, xml.Id);
            if (!HasId(content, xml.Id, at, path, log))
                return;

            content.Wrote(Kinds.LootRules, xml.Id, file);

            if (HasUnknownName(content, file, path))
            {
                content.Reject(Kinds.LootRules, xml.Id);
                return;
            }

            var set = new LootRuleSet { Id = xml.Id, Mod = content.Id, File = file };
            for (int i = 0; i < xml.Rules.Count; i++)
            {
                // A rule with an unknown name is left out; one in its <Datapads> costs the datapads only.
                string rulePath = path + "/Rule[" + i + "]";
                if (HasUnknownName(content, file, rulePath))
                    continue;

                // Not read at all: what seems to be missing in it may be there under the unknown name.
                if (HasUnknownName(content, file, rulePath + "/Datapads[0]"))
                    xml.Rules[i].Datapads = null;

                LootRule rule = LootRule(xml.Rules[i], "rule " + (i + 1) + ": ", at, log);
                if (rule == null)
                    continue;

                rule.Number = i + 1;
                set.Rules.Add(rule);
            }

            content.LootRuleSets.Add(set);
        }

        internal static BlockMatch ReadBlockMatch(BlockXml block, Where at, ContentLog log, string which)
        {
            string type;
            if (!Fields.BlockType.TryRead(block.Type, at, log, out type, which)) return null;

            // Without Subtype, or with an empty one, every subtype matches.
            return new BlockMatch { Type = type, Subtype = string.IsNullOrEmpty(block.Subtype) ? null : block.Subtype };
        }

        // Null, after an error, when the rule can't be used.
        private static LootRule LootRule(LootRuleXml xml, string which, Where at, ContentLog log)
        {
            var rule = new LootRule();
            bool ok = Fields.Container.TryRead(xml.Container, at, log, out rule.Container, which);

            if (xml.Blocks.Count < ContentRules.MinimumBlocks)
            {
                log.Error(at, which + "needs at least one <Block>, or it fills nothing");
                ok = false;
            }

            foreach (BlockXml block in xml.Blocks)
            {
                var match = ReadBlockMatch(block, at, log, which);
                if (match == null) ok = false;
                else rule.Blocks.Add(match);
            }

            if (xml.Count != null && xml.Fraction != null)
            {
                log.Error(at, which + "has both Count and Fraction; a rule fills a number of blocks or a share of them");
                ok = false;
            }
            else if (xml.Count != null)
                rule.Count = Fields.OptionalCount.Read(xml.Count, at, log, ref ok, which);
            else if (xml.Fraction != null)
                rule.Fraction = Fields.Fraction.Read(xml.Fraction, at, log, ref ok, which);
            else
            {
                log.Error(at, which + "needs a Count or a Fraction: how many of the matching blocks get filled");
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
            var drop = new DatapadDrop();
            bool ok = Fields.From.TryRead(xml.From, at, log, out drop.From, which);
            drop.Chance = Fields.Chance.Read(xml.Chance, at, log, ref ok, which);
            drop.Count = Fields.Count.Read(xml.Count, at, log, ref ok, which);
            if (!ok)
                return null;
            drop.From = ContentIds.Qualify(drop.From, at.Mod);
            return drop;
        }

        private static void AddDatapadSet(ModContent content, DatapadSetXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.DatapadSet, xml.Id);
            if (!HasId(content, xml.Id, at, path, log))
                return;

            content.Wrote(Kinds.DatapadSet, xml.Id, file);

            if (HasUnknownName(content, file, path))
            {
                content.Reject(Kinds.DatapadSet, xml.Id);
                return;
            }

            var set = new DatapadSet { Id = xml.Id, Mod = content.Id, File = file };
            for (int i = 0; i < xml.Datapads.Count; i++)
            {
                if (HasUnknownName(content, file, path + "/Datapad[" + i + "]"))
                    continue;

                DatapadXml datapad = xml.Datapads[i];
                string which = "datapad " + (i + 1) + (string.IsNullOrEmpty(datapad.Title) ? "" : " '" + datapad.Title + "'") + ": ";
                var entry = new DatapadEntry();
                bool ok = Fields.Title.TryRead(datapad.Title, at, log, out entry.Title, which);

                string problem;
                if (ok && !DatapadText.CleanTitle(datapad.Title, out entry.Title, out problem))
                {
                    log.Error(at, which + problem);
                    ok = false;
                }
                if (!DatapadText.Clean(datapad.Body, out entry.Body, out problem))
                {
                    log.Error(at, which + problem);
                    ok = false;
                }

                // The game cuts a longer title or text without a word, and the story loses its
                // end. Each limit has an error of its own (DatapadText). A blank title, or one
                // with wrong braces, is measured as written: its entry is left out all the same,
                // and the author learns every other limit it breaks.
                string title = entry.Title ?? datapad.Title ?? "";
                if (ContentRules.Title.ExceedsLimit(title.Length))
                {
                    log.Error(at, which + "its Title is " + title.Length + " UTF-16 units long (most characters are one unit, an emoji two), and the game keeps only the first "
                        + DatapadText.MaxTitleLength + ". The datapad is left out");
                    ok = false;
                }

                if (entry.Body != null && ContentRules.Body.ExceedsLimit(entry.Body.Length))
                {
                    log.Error(at, which + "its text is " + entry.Body.Length + " UTF-16 units long once its indentation is removed (most characters are one unit, a line break too), and a datapad may have at most "
                        + DatapadText.MaxBodyLength + ": the game keeps " + (DatapadText.MaxBodyLength + 1) + ", but its datapad screen cuts the last one off when a player opens the datapad and saves it. The datapad is left out");
                    ok = false;
                }

                if (entry.Body != null)
                {
                    int bytes = Encoding.UTF8.GetByteCount(title) + Encoding.UTF8.GetByteCount(entry.Body);
                    if (bytes > DatapadText.MaxBytes)
                    {
                        log.Error(at, which + "its Title and text together are " + bytes + " bytes of UTF-8 once the indentation is removed, and a datapad may have at most " + DatapadText.MaxBytes
                            + ": the game sends a new datapad to a client at once, in one network packet, and a larger one may never arrive. An ASCII letter is one byte, '\u00E4' two and '\u754C' three. The datapad is left out");
                        ok = false;
                    }
                }

                // The game can break such a character on its way to a client, and the XML
                // sector file loses it (DatapadText.HasSurrogate). The text as written: cleaning
                // only takes out spaces, tabs, line ends and doubled braces, and a text it refuses
                // is checked all the same.
                ok &= CheckCharacters(title, "Title", which, at, log);
                ok &= CheckCharacters(datapad.Body, "text", which, at, log);
                entry.Weight = Fields.Weight.Read(datapad.Weight, at, log, ref ok, which);

                if (!ok)
                    continue;

                // A weight of 0 is said in the validator, of the sets that are kept.
                entry.Number = i + 1;
                set.Entries.Add(entry);
            }

            content.DatapadSets.Add(set);
        }

        private static bool CheckCharacters(string text, string part, string which, Where at, ContentLog log)
        {
            if (text == null || !DatapadText.HasSurrogate(text)) return true;
            log.Error(at, which + "its " + part + " holds a character outside the Basic Multilingual Plane, such as an emoji. The game can't send such a character to a client safely, "
                + "and a world loaded from its XML sector file loses it. The datapad is left out");
            return false;
        }

        private static void AddProcessingRules(ModContent content, ProcessingRulesXml xml, string file, string path, ContentLog log)
        {
            var at = new Where(content.Id, file, Kinds.ProcessingRules, xml.Id);
            if (!HasId(content, xml.Id, at, path, log))
                return;

            content.Wrote(Kinds.ProcessingRules, xml.Id, file);

            // Unlike a loot rule, a rule here is not left out on its own: with one rule
            // missing, a piece would spawn with blocks or items the author meant to take out.
            // So a mistake anywhere in the set costs the set, and with it what names it.
            bool ok = !HasUnknownName(content, file, path);

            // Each kind is numbered on its own: the messages name the element too.
            var set = new ProcessingRuleSet { Id = xml.Id, Mod = content.Id, File = file };
            for (int i = 0; i < xml.RemoveBlocks.Count; i++)
            {
                RemoveBlocksXml remove = xml.RemoveBlocks[i];
                var rule = new RemoveBlocksRule();
                Fill(rule, remove.Name, remove.Type, remove.Subtype);

                if (rule.Name == null && rule.Type == null && rule.Subtype == null)
                {
                    // A mistyped attribute is reported as the unknown name it is.
                    if (!MistypedAt(content, file, path + "/RemoveBlocks[" + i + "]"))
                        log.Error(at, "rule " + (i + 1) + ": <RemoveBlocks> needs a Name, a Type or a Subtype, or it would match every block");
                    ok = false;
                    continue;
                }

                set.RemoveBlocks.Add(rule);
            }

            for (int i = 0; i < xml.ClearInventories.Count; i++)
            {
                ClearInventoriesXml clear = xml.ClearInventories[i];
                var rule = new ClearInventoriesRule();
                Fill(rule, clear.Name, clear.Type, clear.Subtype);

                // Without any of the three the rule is meant for every block. One that writes
                // them and leaves them all empty may have lost its value by mistake.
                bool written = clear.Name != null || clear.Type != null || clear.Subtype != null;
                if (written && rule.Name == null && rule.Type == null && rule.Subtype == null)
                {
                    if (!MistypedAt(content, file, path + "/ClearInventories[" + i + "]"))
                        log.Error(at, "rule " + (i + 1) + ": <ClearInventories> leaves every Name, Type and Subtype it writes empty. Write the block it is for, or none of the three to clear every block");
                    ok = false;
                    continue;
                }

                set.ClearInventories.Add(rule);
            }

            if (!ok)
            {
                log.Error(at, "this set has an error (see above). With a rule missing, pieces would keep blocks or items they are meant to lose, so the set is not used");
                content.Reject(Kinds.ProcessingRules, xml.Id);
                return;
            }

            content.ProcessingRuleSets.Add(set);
        }

        // An attribute that is written empty selects as one that is not written.
        private static void Fill(BlockSelector rule, string name, string type, string subtype)
        {
            rule.Name = string.IsNullOrEmpty(name) ? null : name;
            rule.Type = string.IsNullOrEmpty(type) ? null : type;
            rule.Subtype = string.IsNullOrEmpty(subtype) ? null : subtype;
        }
    }
}
