using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Scrapyard.Engine;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public class LootRollTests
    {
        private const string Cargo = "CargoContainer";
        private const string Drill = "Drill";
        private const string Locker = "Cockpit";
        private const string Shelf = "Refinery";

        // The largest double below 1: the boundary a generator's NextDouble() may never reach,
        // above anything the Framework's System.Random actually returns.
        private const double Top = 0.99999999999999989;

        private readonly Dictionary<string, DatapadSet> _sets = new Dictionary<string, DatapadSet>();
        private readonly Dictionary<string, HashSet<int>> _used = new Dictionary<string, HashSet<int>>();

        // --- building blocks ----------------------------------------------------------------

        private static LootBlock Block(string type, string subtype, int x, long grid = 1)
        {
            return new LootBlock(type, subtype, grid, new Vector3I(x, 0, 0), grid * 1000 + x);
        }

        private static List<LootBlock> Blocks(string type, int count, long grid = 1)
        {
            var blocks = new List<LootBlock>();
            for (int i = 0; i < count; i++)
                blocks.Add(Block(type, "", i, grid));
            return blocks;
        }

        private static BlockMatch Match(string type, string subtype = null)
        {
            return new BlockMatch { Type = type, Subtype = subtype };
        }

        private static LootRule Counted(string container, int min, int max, params BlockMatch[] blocks)
        {
            return new LootRule { Container = container, Count = new IntRange(min, max), Blocks = blocks.ToList() };
        }

        private static LootRule Share(string container, float fraction, params BlockMatch[] blocks)
        {
            return new LootRule { Container = container, Fraction = fraction, Blocks = blocks.ToList() };
        }

        private static LootRule With(LootRule rule, string from, float chance, int min, int max)
        {
            rule.Datapads = new DatapadDrop { From = from, Chance = chance, Count = new IntRange(min, max) };
            return rule;
        }

        private static LootRuleSet Rules(params LootRule[] rules)
        {
            var set = new LootRuleSet { Mod = "Mod", Id = "Loot" };
            for (int i = 0; i < rules.Length; i++)
            {
                rules[i].Number = i + 1;
                set.Rules.Add(rules[i]);
            }

            return set;
        }

        private static DatapadEntry Story(string title, float weight = 1)
        {
            return new DatapadEntry { Title = title, Body = title + "'s body", Weight = weight };
        }

        private DatapadSet Set(string mod, string id, params DatapadEntry[] entries)
        {
            var set = new DatapadSet { Mod = mod, Id = id, Entries = entries.ToList() };
            _sets.Add(set.Key, set);
            return set;
        }

        private PieceLoot Roll(LootRuleSet rules, IList<LootBlock> blocks, Random random)
        {
            return LootRoll.Of(rules, blocks, _sets, _used, random);
        }

        // --- what is expected ---------------------------------------------------------------

        // One text per block: "-" untouched, "F <container>" filled, and
        // " +<title>" for a datapad. Whatever a block should not have shows too.
        private static string Describe(BlockLoot block)
        {
            string text = block.Action == LootAction.Untouched ? "-" : "F " + block.Container;
            if (block.Action != LootAction.Filled && block.Container != null)
                text += " container " + block.Container;
            if (block.Datapad != null)
                text += " +" + block.Datapad.Title;
            return text;
        }

        private static void Expect(PieceLoot loot, IList<LootBlock> blocks, params string[] expected)
        {
            Assert.Equal(blocks.Count, loot.Blocks.Count);
            for (int i = 0; i < blocks.Count; i++)
                Assert.Same(blocks[i], loot.Blocks[i].Block);
            Assert.Equal(expected, loot.Blocks.Select(Describe).ToArray());
        }

        // "Key: 1 3; Other: 0", keys in ordinal order, indices ascending.
        private void ExpectUsed(string expected)
        {
            string actual = string.Join("; ", _used.Keys.OrderBy(k => k, StringComparer.Ordinal)
                .Select(k => k + ": " + string.Join(" ", _used[k].OrderBy(i => i))));
            Assert.Equal(expected, actual);
        }

        // --- the order of draws -------------------------------------------------------------

        [Fact]
        public void SeededOverlappingRulesKeepThePicksStoriesAndNextDraw()
        {
            Set("Mod", "S", Story("A"), Story("B"), Story("C"));
            var rules = Rules(
                With(Counted("First", 2, 2, Match("MyObjectBuilder_CargoContainer"), Match(Cargo, "Small")),
                    "Mod/S", 1, 1, 1),
                Counted("Later", 1, 1, Match(Cargo, "Small")));
            var blocks = Enumerable.Range(0, 5).Select(i => Block(Cargo, "Small", i)).ToList();
            var random = new Random(14);

            var result = Roll(rules, blocks, random);

            Expect(result, blocks, "-", "-", "F First", "F Later", "F First +A");
            ExpectUsed("Mod/S: 0");
            Assert.Equal(936774940, random.Next());
        }

        [Fact]
        public void TwoOverlappingRulesOverTwoPiecesShareUsed()
        {
            Set("Mod", "S", Story("A"), Story("B"), Story("C"));
            LootRuleSet rules = Rules(
                With(Counted("Loot", 1, 3, Match(Cargo)), "Mod/S", 0.5f, 1, 2),
                Counted("Rest", 1, 1, Match(Cargo, "Large")));

            var first = new List<LootBlock> { Block(Cargo, "Small", 0), Block(Cargo, "Large", 1), Block(Cargo, "Large", 2), Block(Drill, "", 3) };
            var random = new RandomScript()
                .Double(0.4)        // rule 1: 1 + 0.4 * 3 = two of the three cargo blocks
                .Below(3, 2)        // block 2
                .Below(2, 0)        // block 0
                .Double(0.3)        // the chance, below 0.5
                .Double(0.9)        // two datapads, both filled blocks, no pick
                .Double(0.5)        // block 0: 1.5 of A, B, C falls on B
                .Double(0.75)       // block 2: 1.5 of A, C falls on C
                .Double(0.0);       // rule 2: one, its only candidate is block 1
            Expect(Roll(rules, first, random), first, "F Loot +B", "F Rest", "F Loot +C", "-");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 1 2");

            var second = new List<LootBlock> { Block(Cargo, "Large", 0, 2), Block(Cargo, "Small", 1, 2) };
            random = new RandomScript()
                .Double(0.0)        // rule 1: one of two
                .Below(2, 1)        // block 1
                .Double(0.1)        // the chance
                .Double(0.0)        // one datapad
                .Double(0.99)       // only A is left
                .Double(0.5);       // rule 2: block 0
            Expect(Roll(rules, second, random), second, "F Rest", "F Loot +A");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0 1 2");
        }

        [Fact]
        public void AProperSubsetOfSixCandidatesChecksEveryMaxAndKeepsTheOrderOfThoseLeft()
        {
            List<LootBlock> blocks = Blocks(Cargo, 6);
            var random = new RandomScript()
                .Double(0.5)
                .Below(6, 5)        // block 5; left 0 1 2 3 4
                .Below(5, 0)        // block 0; left 1 2 3 4
                .Below(4, 2)        // block 3; left 1 2 4
                .Below(3, 1);       // block 2; left 1 4

            Expect(Roll(Rules(Counted("A", 4, 4, Match(Cargo))), blocks, random), blocks, "F A", "-", "F A", "F A", "-", "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void ARuleWhoseMatchesWereAllFilledEarlierDrawsNothing()
        {
            Set("Mod", "S", Story("A"), Story("B"));
            List<LootBlock> blocks = Blocks(Cargo, 2);
            var random = new RandomScript().Double(0.5);

            PieceLoot loot = Roll(Rules(Counted("A", 2, 2, Match(Cargo)), With(Counted("B", 1, 5, Match(Cargo)), "Mod/S", 1, 1, 1)), blocks, random);

            Expect(loot, blocks, "F A", "F A");
            random.AssertUsedUp();
            ExpectUsed("");
        }

        [Fact]
        public void AFixedCountCostsItsDrawAndAFractionNone()
        {
            var blocks = new List<LootBlock> { Block(Cargo, "", 0), Block(Cargo, "", 1), Block(Cargo, "", 2), Block(Drill, "", 3), Block(Drill, "", 4) };
            var random = new RandomScript()
                .Double(Top)        // the fixed count of two
                .Below(3, 1)        // block 1
                .Below(2, 1)        // block 2
                .Below(2, 0);       // the half of two drills is one, without a draw for it: drill 3

            Expect(Roll(Rules(Counted("A", 2, 2, Match(Cargo)), Share("B", 0.5f, Match(Drill))), blocks, random), blocks, "-", "F A", "F A", "F B", "-");
            random.AssertUsedUp();
        }

        [Fact]
        public void AChanceOfZeroOrOneStillCostsItsDraw()
        {
            Set("Mod", "S", Story("One"), Story("Two"));
            var blocks = new List<LootBlock> { Block(Cargo, "", 0), Block(Drill, "", 1) };
            var random = new RandomScript()
                .Double(0.3)        // rule 1's count
                .Double(0.0)        // chance 0: even 0 is not below it
                .Double(0.6)        // rule 2's count
                .Double(Top)        // chance 1: everything is below it
                .Double(0.0)        // one datapad
                .Double(0.0);       // the story: One

            PieceLoot loot = Roll(Rules(
                With(Counted("A", 1, 1, Match(Cargo)), "Mod/S", 0, 1, 1),
                With(Counted("B", 1, 1, Match(Drill)), "Mod/S", 1, 1, 1)), blocks, random);

            Expect(loot, blocks, "F A", "F B +One");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0");
        }

        [Fact]
        public void ADrawEqualToTheChanceFailsAndOneJustBelowPasses()
        {
            Set("Mod", "S", Story("One"));
            LootRuleSet rules = Rules(With(Counted("A", 1, 1, Match(Cargo)), "Mod/S", 0.25f, 1, 1));

            List<LootBlock> first = Blocks(Cargo, 1);
            var random = new RandomScript().Double(0).Double(0.25);
            Expect(Roll(rules, first, random), first, "F A");
            random.AssertUsedUp();
            ExpectUsed("");

            List<LootBlock> second = Blocks(Cargo, 1, 2);
            random = new RandomScript().Double(0).Double(0.24999999999999997).Double(0).Double(0);
            Expect(Roll(rules, second, random), second, "F A +One");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0");
        }

        [Fact]
        public void NoCountIsDrawnAfterAFailedChance()
        {
            Set("Mod", "S", Story("One"), Story("Two"), Story("Three"));
            List<LootBlock> blocks = Blocks(Cargo, 3);
            var random = new RandomScript().Double(0).Double(0.7);

            PieceLoot loot = Roll(Rules(With(Counted("A", 3, 3, Match(Cargo)), "Mod/S", 0.5f, 0, 3)), blocks, random);

            Expect(loot, blocks, "F A", "F A", "F A");
            random.AssertUsedUp();
            Assert.Equal(2, random.Made);
        }

        [Fact]
        public void AMissingEmptyAllZeroOrUsedUpSetCostsNoDrawAndTheLootIsStillFilled()
        {
            Set("Mod", "Empty");
            Set("Mod", "Zero", Story("Never", 0), Story("Nor", 0));
            Set("Mod", "Spent", Story("Read"), Story("Never", 0));
            _used["Mod/Spent"] = new HashSet<int> { 0 };
            var blocks = new List<LootBlock> { Block(Cargo, "", 0), Block(Drill, "", 1), Block(Locker, "", 2), Block(Shelf, "", 3) };
            var random = new RandomScript().Double(0.5).Double(0.5).Double(0.5).Double(0.5);

            PieceLoot loot = Roll(Rules(
                With(Counted("A", 1, 1, Match(Cargo)), "Mod/Missing", 1, 1, 1),
                With(Counted("B", 1, 1, Match(Drill)), "Mod/Empty", 1, 1, 1),
                With(Counted("C", 1, 1, Match(Locker)), "Mod/Zero", 1, 1, 1),
                With(Counted("D", 1, 1, Match(Shelf)), "Mod/Spent", 1, 1, 1)), blocks, random);

            Expect(loot, blocks, "F A", "F B", "F C", "F D");
            random.AssertUsedUp();
            ExpectUsed("Mod/Spent: 0");
        }

        [Fact]
        public void MoreDatapadsThanStoriesLeftGiveTheOneStoryToTheBlockTheScriptPicks()
        {
            Set("Mod", "S", Story("One"), Story("Two"));
            _used["Mod/S"] = new HashSet<int> { 0 };
            List<LootBlock> blocks = Blocks(Cargo, 3);
            var random = new RandomScript()
                .Double(0)          // three of three, no pick
                .Double(0.5)        // the chance
                .Double(0)          // three datapads, cut to the one story left
                .Below(3, 2)        // the one target: block 2, not the first
                .Double(0);         // the story: Two

            PieceLoot loot = Roll(Rules(With(Counted("A", 3, 3, Match(Cargo)), "Mod/S", 1, 3, 3)), blocks, random);

            Expect(loot, blocks, "F A", "F A", "F A +Two");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0 1");
        }

        // --- matching -----------------------------------------------------------------------

        [Theory]
        [InlineData("CargoContainer")]
        [InlineData("MyObjectBuilder_CargoContainer")]
        public void BothSpellingsOfATypeMatch(string type)
        {
            var blocks = new List<LootBlock> { Block(Cargo, "Large", 0) };
            var random = new RandomScript().Double(0);

            Expect(Roll(Rules(Counted("A", 1, 1, Match(type))), blocks, random), blocks, "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void ABlockMatchedByALaterBlockOfTheRuleIsACandidate()
        {
            var blocks = new List<LootBlock> { Block(Cargo, "", 0) };
            var random = new RandomScript().Double(0);

            Expect(Roll(Rules(Counted("A", 1, 1, Match(Drill), Match(Cargo))), blocks, random), blocks, "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void AnotherCaseDoesNotMatch()
        {
            var blocks = new List<LootBlock> { Block(Cargo, "Large", 0) };
            var random = new RandomScript();

            PieceLoot loot = Roll(Rules(Counted("A", 1, 1, Match("cargocontainer")), Counted("B", 1, 1, Match(Cargo, "large"))), blocks, random);

            Expect(loot, blocks, "-");
            random.AssertUsedUp();
        }

        [Fact]
        public void TheGamesEmptySubtypeMatchesARuleWithoutOneAndNotOneWithOne()
        {
            var blocks = new List<LootBlock> { Block(Cargo, "", 0) };

            var random = new RandomScript();
            Expect(Roll(Rules(Counted("A", 1, 1, Match(Cargo, "Large"))), blocks, random), blocks, "-");
            random.AssertUsedUp();

            random = new RandomScript().Double(0);
            Expect(Roll(Rules(Counted("A", 1, 1, Match(Cargo))), blocks, random), blocks, "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void ABlockBothBlocksOfARuleMatchIsOneCandidate()
        {
            // Counted twice there would be three candidates for two, and picks drawn.
            var blocks = new List<LootBlock> { Block(Cargo, "Large", 0), Block(Cargo, "Small", 1) };
            var random = new RandomScript().Double(0);

            Expect(Roll(Rules(Counted("A", 2, 2, Match(Cargo), Match(Cargo, "Large"))), blocks, random), blocks, "F A", "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void BlocksOnTwoGridsWithTheSameMinAreTwoBlocks()
        {
            var blocks = new List<LootBlock> { Block(Cargo, "", 0, 1), Block(Cargo, "", 0, 2) };
            var random = new RandomScript().Double(0).Below(2, 1);

            Expect(Roll(Rules(Counted("A", 1, 1, Match(Cargo))), blocks, random), blocks, "-", "F A");
            random.AssertUsedUp();
        }

        // --- outcomes -----------------------------------------------------------------------

        [Fact]
        public void ABlockNoRuleMatchesAndOneMatchedAndNotPickedAreBothUntouched()
        {
            var blocks = new List<LootBlock> { Block(Drill, "", 0), Block(Cargo, "", 1), Block(Cargo, "", 2) };
            var random = new RandomScript().Double(0).Below(2, 1);

            Expect(Roll(Rules(Counted("A", 1, 1, Match(Cargo))), blocks, random), blocks, "-", "-", "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void ALaterRuleFillsABlockAnEarlierOneMatchedAndDidNotPick()
        {
            var blocks = new List<LootBlock> { Block(Cargo, "Large", 0), Block(Cargo, "Small", 1) };
            var random = new RandomScript()
                .Double(0)          // rule 1: one of two
                .Below(2, 1)        // the small one
                .Double(0);         // rule 2: the large one, matched by rule 1 and left

            Expect(Roll(Rules(Counted("A", 1, 1, Match(Cargo)), Counted("B", 1, 1, Match(Cargo, "Large"))), blocks, random), blocks, "F B", "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void ACountOfZeroAndAFractionOfZeroFillNothing()
        {
            Set("Mod", "S", Story("One"));
            var blocks = new List<LootBlock> { Block(Cargo, "", 0), Block(Drill, "", 1), Block(Locker, "", 2) };
            var random = new RandomScript().Double(0.5);

            PieceLoot loot = Roll(Rules(
                With(Counted("A", 0, 0, Match(Cargo)), "Mod/S", 1, 1, 1),
                With(Share("B", 0, Match(Drill)), "Mod/S", 1, 1, 1)), blocks, random);

            Expect(loot, blocks, "-", "-", "-");
            random.AssertUsedUp();
            ExpectUsed("");
        }

        [Fact]
        public void ARuleThatPicksNothingLeavesItsCandidatesToALaterRule()
        {
            Set("Mod", "S", Story("One"));
            var blocks = new List<LootBlock> { Block(Cargo, "", 0), Block(Cargo, "", 1) };
            var random = new RandomScript()
                .Double(0.5)        // rule 1: its count of 0, and no draw for its datapads
                .Double(0)          // rule 2: one of the same two candidates
                .Below(2, 1);       // block 1

            PieceLoot loot = Roll(Rules(
                With(Counted("A", 0, 0, Match(Cargo)), "Mod/S", 1, 1, 1),
                Counted("B", 1, 1, Match(Cargo))), blocks, random);

            Expect(loot, blocks, "-", "F B");
            random.AssertUsedUp();
            ExpectUsed("");
        }

        // --- how many -----------------------------------------------------------------------

        [Theory]
        [InlineData(0.5f, 5, 3)]
        [InlineData(0.7f, 5, 4)]        // 3.5 in single precision; in double 3.4999999 and three
        [InlineData(0.0001f, 5, 1)]
        [InlineData(0.3f, 5, 2)]
        [InlineData(0.2f, 4, 1)]
        [InlineData(1f, 5, 5)]
        public void AFractionIsRoundedInSinglePrecisionHalfAwayFromZero(float fraction, int candidates, int filled)
        {
            List<LootBlock> blocks = Blocks(Cargo, candidates);
            var random = new RandomScript();
            if (filled < candidates)
            {
                for (int n = 0; n < filled; n++)
                    random.Below(candidates - n, 0);
            }

            var expected = new string[candidates];
            for (int i = 0; i < candidates; i++)
                expected[i] = i < filled ? "F A" : "-";

            Expect(Roll(Rules(Share("A", fraction, Match(Cargo))), blocks, random), blocks, expected);
            random.AssertUsedUp();
        }

        [Fact]
        public void ALaterHalfIsCountedFromTheCandidatesLeft()
        {
            List<LootBlock> blocks = Blocks(Cargo, 5);
            var random = new RandomScript()
                .Double(0)          // rule 1: two of five
                .Below(5, 0)        // block 0
                .Below(4, 0)        // block 1
                .Below(3, 2)        // rule 2: half of three is two; block 4
                .Below(2, 0);       // block 2

            Expect(Roll(Rules(Counted("A", 2, 2, Match(Cargo)), Share("B", 0.5f, Match(Cargo))), blocks, random), blocks, "F A", "F A", "F B", "-", "F B");
            random.AssertUsedUp();
        }

        [Fact]
        public void ACountRangeReachesBothItsEnds()
        {
            LootRuleSet rules = Rules(Counted("A", 1, 4, Match(Cargo)));

            List<LootBlock> low = Blocks(Cargo, 6);
            var random = new RandomScript().Double(0).Below(6, 0);
            Expect(Roll(rules, low, random), low, "F A", "-", "-", "-", "-", "-");
            random.AssertUsedUp();

            List<LootBlock> high = Blocks(Cargo, 6, 2);
            random = new RandomScript().Double(Top).Below(6, 0).Below(5, 0).Below(4, 0).Below(3, 0);
            Expect(Roll(rules, high, random), high, "F A", "F A", "F A", "F A", "-", "-");
            random.AssertUsedUp();
        }

        [Theory]
        [InlineData(10, 10, 0.0)]
        [InlineData(int.MaxValue, int.MaxValue, 0.0)]
        [InlineData(0, int.MaxValue, Top)]
        public void ACountAboveTheCandidatesTakesAllWithoutAPick(int min, int max, double drawn)
        {
            List<LootBlock> blocks = Blocks(Cargo, 3);
            var random = new RandomScript().Double(drawn);

            Expect(Roll(Rules(Counted("A", min, max, Match(Cargo))), blocks, random), blocks, "F A", "F A", "F A");
            random.AssertUsedUp();
        }

        // --- datapads -----------------------------------------------------------------------

        [Fact]
        public void TheDatapadCountReachesBothEndsZeroAmongThem()
        {
            Set("Mod", "S", Story("One"), Story("Two"), Story("Three"), Story("Four"));
            LootRuleSet rules = Rules(With(Counted("A", 3, 3, Match(Cargo)), "Mod/S", 1, 0, 2));

            List<LootBlock> low = Blocks(Cargo, 3);
            var random = new RandomScript().Double(0).Double(0).Double(0);
            Expect(Roll(rules, low, random), low, "F A", "F A", "F A");
            random.AssertUsedUp();
            ExpectUsed("");

            List<LootBlock> high = Blocks(Cargo, 3, 2);
            random = new RandomScript()
                .Double(0)          // three of three
                .Double(0)          // the chance
                .Double(Top)        // two datapads
                .Below(3, 2)        // block 2
                .Below(2, 0)        // block 0
                .Double(0)          // block 2's story: One
                .Double(0);         // block 0's story: Two
            Expect(Roll(rules, high, random), high, "F A +Two", "F A", "F A +One");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0 1");
        }

        [Fact]
        public void ADatapadCountAboveTheBlocksFilledGivesOneToEach()
        {
            Set("Mod", "S", Story("One"), Story("Two"), Story("Three"), Story("Four"), Story("Five"));
            List<LootBlock> blocks = Blocks(Cargo, 2);
            var random = new RandomScript().Double(0).Double(0).Double(0).Double(0).Double(0);

            PieceLoot loot = Roll(Rules(With(Counted("A", 2, 2, Match(Cargo)), "Mod/S", 1, 5, 5)), blocks, random);

            Expect(loot, blocks, "F A +One", "F A +Two");
            random.AssertUsedUp();
        }

        [Fact]
        public void DatapadsGoToDistinctFilledBlocksWithDistinctStoriesWhateverTheGenerator()
        {
            Set("Mod", "S", Story("One"), Story("Two", 2), Story("Three", 0.5f), Story("Four"));
            LootRuleSet rules = Rules(With(Counted("A", 1, 6, Match(Cargo)), "Mod/S", 1, 0, 6));
            List<LootBlock> blocks = Blocks(Cargo, 6);

            for (int seed = 0; seed < 300; seed++)
            {
                _used.Clear();
                PieceLoot loot = Roll(rules, blocks, new Random(seed));

                List<BlockLoot> withDatapad = loot.Blocks.Where(b => b.Datapad != null).ToList();
                int filled = loot.Blocks.Count(b => b.Action == LootAction.Filled);
                Assert.All(withDatapad, b => Assert.Equal(LootAction.Filled, b.Action));
                Assert.True(withDatapad.Count <= Math.Min(filled, 4));
                Assert.Equal(withDatapad.Count, withDatapad.Select(b => b.Datapad).Distinct().Count());
                Assert.Equal(withDatapad.Count, _used.ContainsKey("Mod/S") ? _used["Mod/S"].Count : 0);
            }
        }

        [Fact]
        public void UnequalWeightsWithAZeroAmongThemAndADrawOnACumulativeBoundary()
        {
            Set("Mod", "S", Story("Light"), Story("Never", 0), Story("Heavy", 3));
            LootRuleSet rules = Rules(With(Counted("A", 1, 1, Match(Cargo)), "Mod/S", 1, 1, 1));

            // Weights 1 and 3: a quarter of the range is exactly the end of Light's share.
            List<LootBlock> first = Blocks(Cargo, 1);
            var random = new RandomScript().Double(0).Double(0).Double(0).Double(0.25);
            Expect(Roll(rules, first, random), first, "F A +Heavy");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 2");

            _used.Clear();
            random = new RandomScript().Double(0).Double(0).Double(0).Double(0.2499);
            Expect(Roll(rules, first, random), first, "F A +Light");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0");
        }

        [Fact]
        public void AStoryOfWeightZeroDoesNotCountAmongTheStoriesLeft()
        {
            Set("Mod", "S", Story("Never", 0), Story("One"));
            List<LootBlock> blocks = Blocks(Cargo, 2);
            var random = new RandomScript()
                .Double(0)          // two of two
                .Double(0)          // the chance
                .Double(0)          // two datapads, cut to the one story of a weight above 0
                .Below(2, 1)        // block 1
                .Double(0);         // the story: One

            PieceLoot loot = Roll(Rules(With(Counted("A", 2, 2, Match(Cargo)), "Mod/S", 1, 2, 2)), blocks, random);

            Expect(loot, blocks, "F A", "F A +One");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 1");
        }

        [Fact]
        public void DatapadTargetsArePickedInListedOrderAlsoWhenNotAllAreTaken()
        {
            Set("Mod", "S", Story("One"));
            List<LootBlock> blocks = Blocks(Cargo, 3);
            var random = new RandomScript()
                .Double(0)          // two of three
                .Below(3, 2)        // block 2
                .Below(2, 0)        // block 0
                .Double(0)          // the chance
                .Double(0)          // one datapad
                .Below(2, 0)        // the first of the filled blocks 0 and 2, in listed order: block 0
                .Double(0);         // the story

            PieceLoot loot = Roll(Rules(With(Counted("A", 2, 2, Match(Cargo)), "Mod/S", 1, 1, 1)), blocks, random);

            Expect(loot, blocks, "F A +One", "-", "F A");
            random.AssertUsedUp();
        }

        [Fact]
        public void TheWeightsOfTheStoriesLeftStayWithTheirStories()
        {
            // Should A's weight not leave with A, B and C would weigh 1 and 3, and 0.5 fall on C.
            Set("Mod", "S", Story("A"), Story("B", 3), Story("C"));
            List<LootBlock> blocks = Blocks(Cargo, 2);
            var random = new RandomScript()
                .Double(0)          // two of two
                .Double(0)          // the chance
                .Double(0)          // two datapads, both filled blocks
                .Double(0)          // block 0: A
                .Double(0.5);       // block 1: 2 of B 3, C 1 falls on B

            PieceLoot loot = Roll(Rules(With(Counted("Box", 2, 2, Match(Cargo)), "Mod/S", 1, 2, 2)), blocks, random);

            Expect(loot, blocks, "F Box +A", "F Box +B");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0 1");
        }

        [Fact]
        public void TheTitleAndABodyOfSeveralLinesComeOutAsLoaded()
        {
            var entry = new DatapadEntry { Title = "Log of the Hauler", Body = "Day one.\n\nWe found water.\n  Under the ridge, \"deep\".", Weight = 1 };
            Set("Mod", "S", entry);
            List<LootBlock> blocks = Blocks(Cargo, 1);
            var random = new RandomScript().Double(0).Double(0).Double(0).Double(0);

            PieceLoot loot = Roll(Rules(With(Counted("A", 1, 1, Match(Cargo)), "Mod/S", 1, 1, 1)), blocks, random);

            Assert.Same(entry, loot.Blocks[0].Datapad);
            Assert.Equal("Log of the Hauler", loot.Blocks[0].Datapad.Title);
            Assert.Equal("Day one.\n\nWe found water.\n  Under the ridge, \"deep\".", loot.Blocks[0].Datapad.Body);
            random.AssertUsedUp();
        }

        [Fact]
        public void DatapadsOfOneSetThroughTwoRulesAndTwoPiecesKeepTheLoadedIndicesInUsed()
        {
            Set("Mod", "S", Story("Z0", 0), Story("A"), Story("Z1", 0), Story("B", 2), Story("C"));
            LootRuleSet rules = Rules(
                With(Counted("C1", 1, 1, Match(Cargo)), "Mod/S", 1, 1, 1),
                With(Counted("C2", 1, 1, Match(Drill)), "Mod/S", 1, 1, 1));

            var first = new List<LootBlock> { Block(Cargo, "", 0), Block(Drill, "", 1) };
            var random = new RandomScript()
                .Double(0).Double(0).Double(0)
                .Double(0.5)        // 2 of A 1, B 2, C 1 falls on B
                .Double(0).Double(0).Double(0)
                .Double(0.6);       // 1.2 of A 1, C 1 falls on C
            Expect(Roll(rules, first, random), first, "F C1 +B", "F C2 +C");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 3 4");

            var second = new List<LootBlock> { Block(Cargo, "", 0, 2), Block(Drill, "", 1, 2) };
            random = new RandomScript()
                .Double(0).Double(0).Double(0)
                .Double(0.9)        // A, the last one
                .Double(0);         // rule 2's count; the set is used up, nothing more
            Expect(Roll(rules, second, random), second, "F C1 +A", "F C2");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 1 3 4");
        }

        [Fact]
        public void TwoSetsWithTheSameIdFromTwoModsAreUsedApart()
        {
            Set("ModA", "Stories", Story("A1"), Story("A2"));
            Set("ModB", "Stories", Story("B1"), Story("B2"));
            var blocks = new List<LootBlock> { Block(Cargo, "", 0), Block(Drill, "", 1) };
            var random = new RandomScript()
                .Double(0).Double(0).Double(0).Double(0)
                .Double(0).Double(0).Double(0).Double(0);

            PieceLoot loot = Roll(Rules(
                With(Counted("A", 1, 1, Match(Cargo)), "ModA/Stories", 1, 1, 1),
                With(Counted("B", 1, 1, Match(Drill)), "ModB/Stories", 1, 1, 1)), blocks, random);

            Expect(loot, blocks, "F A +A1", "F B +B1");
            random.AssertUsedUp();
            ExpectUsed("ModA/Stories: 0; ModB/Stories: 0");
        }

        [Fact]
        public void ASetOfOneEntryAndACountOfTwoGivesOneDatapadAndTheNextPieceDrawsNoneForIt()
        {
            Set("Mod", "S", Story("Only"));
            LootRuleSet rules = Rules(With(Counted("A", 2, 2, Match(Cargo)), "Mod/S", 1, 2, 2));

            List<LootBlock> first = Blocks(Cargo, 2);
            var random = new RandomScript()
                .Double(0)          // two of two
                .Double(0)          // the chance
                .Double(0)          // two datapads, cut to the one story
                .Below(2, 1)        // block 1
                .Double(0);         // the story
            Expect(Roll(rules, first, random), first, "F A", "F A +Only");
            random.AssertUsedUp();

            List<LootBlock> second = Blocks(Cargo, 2, 2);
            random = new RandomScript().Double(0);
            Expect(Roll(rules, second, random), second, "F A", "F A");
            random.AssertUsedUp();
            ExpectUsed("Mod/S: 0");
        }

        [Fact]
        public void TheDefinitionsAreUnchangedAfterARoll()
        {
            Set("Mod", "S", Story("One"), Story("Two", 0), Story("Three", 2));
            LootRuleSet rules = Rules(
                With(Counted("A", 1, 3, Match(Cargo), Match("MyObjectBuilder_" + Cargo, "Large")), "Mod/S", 0.8f, 1, 2),
                With(Share("B", 0.5f, Match(Drill)), "Mod/S", 1, 0, 3));
            var blocks = new List<LootBlock>();
            blocks.AddRange(Blocks(Cargo, 4));
            blocks.AddRange(Blocks(Drill, 3, 2));
            string before = Snapshot(rules) + Snapshot(_sets);

            var random = new Random(7);
            for (int piece = 0; piece < 5; piece++)
                Roll(rules, blocks, random);

            Assert.Equal(before, Snapshot(rules) + Snapshot(_sets));
        }

        private static string Snapshot(LootRuleSet rules)
        {
            var text = new StringBuilder(rules.Key).Append('\n');
            foreach (LootRule rule in rules.Rules)
            {
                text.Append(rule.Number).Append(' ').Append(rule.Container)
                    .Append(" count ").Append(rule.Count.HasValue ? rule.Count.Value.Min + "-" + rule.Count.Value.Max : "none")
                    .Append(" fraction ").Append(rule.Fraction.HasValue ? rule.Fraction.Value.ToString("R") : "none");
                foreach (BlockMatch match in rule.Blocks)
                    text.Append(" [").Append(match.Type).Append('/').Append(match.Subtype ?? "null").Append(']');
                if (rule.Datapads != null)
                    text.Append(" from ").Append(rule.Datapads.From).Append(' ').Append(rule.Datapads.Chance.ToString("R"))
                        .Append(' ').Append(rule.Datapads.Count.Min).Append('-').Append(rule.Datapads.Count.Max);
                text.Append('\n');
            }

            return text.ToString();
        }

        private static string Snapshot(Dictionary<string, DatapadSet> sets)
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, DatapadSet> set in sets.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                text.Append(set.Key).Append(' ').Append(set.Value.Key).Append('\n');
                foreach (DatapadEntry entry in set.Value.Entries)
                    text.Append(entry.Title).Append('|').Append(entry.Body).Append('|').Append(entry.Weight.ToString("R")).Append('\n');
            }

            return text.ToString();
        }

        // --- nothing to do ------------------------------------------------------------------

        [Fact]
        public void NothingThrowsOrIsDrawnForNoRuleNoBlocksOrARuleThatMatchesNothing()
        {
            Set("Mod", "S", Story("One"));
            var random = new RandomScript();
            List<LootBlock> blocks = Blocks(Cargo, 2);
            LootRuleSet drills = Rules(With(Counted("A", 1, 1, Match(Drill)), "Mod/S", 1, 1, 1));

            Expect(Roll(Rules(), blocks, random), blocks, "-", "-");
            Expect(Roll(drills, new List<LootBlock>(), random), new List<LootBlock>());
            Expect(Roll(drills, blocks, random), blocks, "-", "-");

            Assert.Equal(0, random.Made);
            random.AssertUsedUp();
            ExpectUsed("");
        }
    }
}
