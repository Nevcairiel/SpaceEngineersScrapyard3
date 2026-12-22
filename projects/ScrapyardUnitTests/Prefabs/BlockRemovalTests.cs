using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using VRageMath;
using Xunit;
using Dir = VRageMath.Base6Directions.Direction;

namespace Scrapyard.UnitTests.Prefabs
{
    public class BlockRemovalTests
    {
        private readonly List<PieceProblem> _problems = new List<PieceProblem>();

        // Grid 0: armour, a cargo container "Loot", a small cargo container "Loot", a Remote Control "Loot".
        // Grid 1: armour, a cargo container "Spare".
        private static PrefabBuilder Yard()
        {
            return new PrefabBuilder("Yard")
                .Grid(isStatic: true)
                .Armor(0, 0, 0)
                .Block("CargoContainer", "LargeBlockLargeContainer", 1, 0, 0, b => b.Name = "Loot")
                .Block("CargoContainer", "LargeBlockSmallContainer", 2, 0, 0, b => b.Name = "Loot")
                .Remote(3, 0, 0, b => b.Name = "Loot")
                .Grid()
                .Armor(0, 0, 0)
                .Block("CargoContainer", "LargeBlockLargeContainer", 1, 0, 0, b => b.Name = "Spare");
        }

        private static string Removed(PrefabBuilder prefab, params RemoveBlocksRule[] rules)
        {
            return string.Join(" | ", BlockRemoval.For(prefab.Build(), rules).Select(g => string.Join(",", g.OrderBy(i => i))));
        }

        private static RemoveBlocksRule Rule(string name = null, string type = null, string subtype = null)
        {
            return new RemoveBlocksRule { Name = name, Type = type, Subtype = subtype };
        }

        private PieceMeasure Measure(PrefabBuilder builder, StructureDef structure, params RemoveBlocksRule[] rules)
        {
            PrefabData prefab = builder.Build();
            return PieceMeasurer.Measure(prefab, structure ?? new StructureDef(), BlockRemoval.For(prefab, rules), null, _problems);
        }

        private static string Cleared(PrefabBuilder prefab, params ClearInventoriesRule[] rules)
        {
            return string.Join(" | ", BlockRemoval.For(prefab.Build(), rules).Select(g => string.Join(",", g.OrderBy(i => i))));
        }

        private static ClearInventoriesRule Clear(string name = null, string type = null, string subtype = null)
        {
            return new ClearInventoriesRule { Name = name, Type = type, Subtype = subtype };
        }

        // Measured with both kinds of rule, as content is.
        private PieceMeasure MeasureBoth(PrefabBuilder builder, RemoveBlocksRule[] removals, params ClearInventoriesRule[] clears)
        {
            PrefabData prefab = builder.Build();
            return PieceMeasurer.Measure(prefab, new StructureDef(), BlockRemoval.For(prefab, removals), BlockRemoval.For(prefab, clears), _problems);
        }

        // ---- Which blocks a rule matches ----

        [Fact]
        public void WithoutRulesNothingIsRemoved()
        {
            Assert.Equal(" | ", Removed(Yard()));
        }

        [Fact]
        public void ByName()
        {
            Assert.Equal("1,2,3 | ", Removed(Yard(), Rule(name: "Loot")));
        }

        [Fact]
        public void ByType()
        {
            Assert.Equal("1,2 | 1", Removed(Yard(), Rule(type: "CargoContainer")));
        }

        [Fact]
        public void ByTypeWrittenAsTheFileHasIt()
        {
            Assert.Equal("1,2 | 1", Removed(Yard(), Rule(type: "MyObjectBuilder_CargoContainer")));
        }

        [Fact]
        public void BySubtypeAlone()
        {
            Assert.Equal("1 | 1", Removed(Yard(), Rule(subtype: "LargeBlockLargeContainer")));
        }

        [Fact]
        public void ByTypeAndSubtype()
        {
            Assert.Equal("2 | ", Removed(Yard(), Rule(type: "CargoContainer", subtype: "LargeBlockSmallContainer")));
            Assert.Equal(" | ", Removed(Yard(), Rule(type: "RemoteControl", subtype: "LargeBlockSmallContainer")));
        }

        [Fact]
        public void ByNameAndTypeBothMustMatch()
        {
            Assert.Equal("1,2 | ", Removed(Yard(), Rule(name: "Loot", type: "CargoContainer")));
            Assert.Equal(" | ", Removed(Yard(), Rule(name: "Spare", type: "RemoteControl")));
        }

        [Fact]
        public void ADifferentCaseDoesNotMatch()
        {
            Assert.Equal(" | ", Removed(Yard(), Rule(name: "loot"), Rule(type: "cargocontainer"), Rule(subtype: "largeblocklargecontainer")));
        }

        [Fact]
        public void ABlockWithoutANameIsNotMatchedByName()
        {
            Assert.Equal(" | ", Removed(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Grid().Remote(0, 0, 0), Rule(name: "Loot")));
        }

        [Fact]
        public void SeveralRulesAddUp()
        {
            Assert.Equal("1,2,3 | 1", Removed(Yard(), Rule(name: "Spare"), Rule(name: "Loot"), Rule(type: "RemoteControl")));
        }

        [Fact]
        public void ABlockTheGameDoesNotKnowCanBeRemovedToo()
        {
            Assert.Equal("1", Removed(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false), Rule(type: "Modded")));
        }

        // ---- Which rules need a live block's exact name ----

        [Fact]
        public void NamedHoldsTheNamedRemovalRulesOfEverySet()
        {
            RemoveBlocksRule first = Rule(name: "Loot"), last = Rule(name: "Spare", type: "CargoContainer");
            var content = new ContentRegistry(new ContentLog());
            content.ProcessingRuleSets.Add("A/One", new ProcessingRuleSet
            {
                RemoveBlocks = { first, Rule(type: "RemoteControl") },
                ClearInventories = { Clear(name: "Kept") }
            });
            content.ProcessingRuleSets.Add("B/Two", new ProcessingRuleSet { RemoveBlocks = { Rule(subtype: "Any"), last } });

            Assert.Equal(new BlockSelector[] { first, last }, BlockRemoval.Named(content));
        }

        [Fact]
        public void NamedIsEmptyWithoutContent()
        {
            Assert.Empty(BlockRemoval.Named(null));
            Assert.Empty(BlockRemoval.Named(new ContentRegistry(new ContentLog())));
        }

        [Fact]
        public void AnyRuleOfSeveralCanMatchABlock()
        {
            var block = new BlockData { Name = "Loot", Type = "CargoContainer", Subtype = "Small" };

            Assert.False(BlockRemoval.MatchesAny(new RemoveBlocksRule[0], block));
            Assert.False(BlockRemoval.MatchesAny(new[] { Rule(name: "Spare"), Rule(name: "loot") }, block));
            Assert.True(BlockRemoval.MatchesAny(new[] { Rule(name: "Spare"), Rule("Loot", "CargoContainer", "Small") }, block));
            Assert.False(BlockRemoval.MatchesAny(new[] { Rule("Spare", "CargoContainer", "Small") }, block));
            Assert.False(BlockRemoval.MatchesAny(new[] { Rule("Loot", "RemoteControl", "Small") }, block));
            Assert.False(BlockRemoval.MatchesAny(new[] { Rule("Loot", "CargoContainer", "Large") }, block));
        }

        // ---- Which blocks a clearing rule matches: as a removing rule does ----

        [Fact]
        public void AClearingRuleMatchesByEachPartAsARemovingRuleDoes()
        {
            Assert.Equal("1,2,3 | ", Cleared(Yard(), Clear(name: "Loot")));
            Assert.Equal("1,2 | 1", Cleared(Yard(), Clear(type: "MyObjectBuilder_CargoContainer")));
            Assert.Equal("1 | 1", Cleared(Yard(), Clear(subtype: "LargeBlockLargeContainer")));
            Assert.Equal("2 | ", Cleared(Yard(), Clear(name: "Loot", type: "CargoContainer", subtype: "LargeBlockSmallContainer")));
            Assert.Equal(" | ", Cleared(Yard(), Clear(name: "Spare", type: "CargoContainer", subtype: "LargeBlockSmallContainer")));
            Assert.Equal(" | ", Cleared(Yard(), Clear(name: "loot"), Clear(type: "cargocontainer")));
        }

        [Fact]
        public void AClearingRuleWithoutAnyPartMatchesEveryBlock()
        {
            Assert.Equal("0,1,2,3 | 0,1", Cleared(Yard(), Clear()));
            Assert.Equal("0,1", Cleared(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false), Clear()));
        }

        // ---- What is measured afterwards ----

        [Fact]
        public void TheOrientationStillComesFromARemoteControlThatIsRemoved()
        {
            PieceMeasure piece = Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Armor(0, 0, 1).Remote(0, 1, 0, b => b.Forward = Dir.Right),
                null, Rule(type: "RemoteControl"));

            Assert.Empty(_problems);
            Assert.Equal(OrientationSource.Block, piece.Source);

            // Forward is the grid's right, so the two blocks lie across; the Remote Control's own block is gone from the box.
            Assert.Equal(new Vector3(-2.5f, 0, -1.25f), piece.Box.Min);
            Assert.Equal(new Vector3(2.5f, 2.5f, 1.25f), piece.Box.Max);
        }

        [Fact]
        public void RemovedBlocksAreLeftOutOfEveryCount()
        {
            PieceMeasure piece = Measure(Yard(), null, Rule(name: "Loot"));

            Assert.Empty(_problems);
            Assert.Equal(3, piece.Blocks);
            Assert.Equal(new[] { 1, 2 }, piece.Grids.Select(g => g.Blocks));
            Assert.Equal(new[] { 1, 2, 3 }, piece.Grids[0].Removed);
            Assert.Empty(piece.Grids[1].Removed);
            Assert.False(piece.Grids[0].Ownable);
            Assert.Equal(new[] { "CargoContainer/LargeBlockLargeContainer", "CubeBlock/LargeBlockArmorBlock" }, piece.BlockTypes);
            Assert.Equal(new Vector3(-1.25f), piece.Grids[0].LocalBox.Value.Min);
            Assert.Equal(new Vector3(1.25f), piece.Grids[0].LocalBox.Value.Max);
        }

        [Fact]
        public void ARemovedBlockTheGameDoesNotKnowIsNotReported()
        {
            Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false), null, Rule(type: "Modded"));

            Assert.Empty(_problems);
        }

        [Fact]
        public void AGridThatLosesEveryBlockHasNoPartInThePiece()
        {
            // The second grid stands 50 m away; what the game doesn't know on it goes with the rest.
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid(isStatic: true).Armor(0, 0, 0)
                .Grid(isStatic: true, saved: MatrixD.CreateTranslation(50, 0, 0))
                    .Block("CargoContainer", "X", 0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false),
                null, Rule(type: "CargoContainer"));

            Assert.Equal(0, piece.Grids[1].Blocks);
            Assert.Equal(2, piece.Grids[1].BlocksInFile);
            Assert.Equal(new[] { 0, 1 }, piece.Grids[1].Removed);
            Assert.Null(piece.Grids[1].LocalBox);
            Assert.Equal(0, piece.Grids[1].Lowest);
            Assert.Equal(new Vector3(-1.25f, 0, -1.25f), piece.Box.Min);
            Assert.Equal(new Vector3(1.25f, 2.5f, 1.25f), piece.Box.Max);
        }

        [Fact]
        public void AGridOfBlocksTheGameDoesNotKnowHasNoPartEither()
        {
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0)
                .Grid().Block("Modded", "Thing", 0, 0, 0, b => b.Known = false).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false),
                null);

            Assert.Equal(0, piece.Grids[1].Blocks);
            Assert.Equal(new[] { 0, 1 }, piece.Grids[1].Removed);
            Assert.Empty(piece.Grids[0].Removed);
        }

        [Fact]
        public void ASmallStaticGridThatIsEmptiedIsNoError()
        {
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid(isStatic: true).Armor(0, 0, 0)
                .Grid(large: false, isStatic: true).Block("CargoContainer", "X", 0, 0, 0),
                null, Rule(type: "CargoContainer"));

            Assert.NotNull(piece);
            Assert.Empty(_problems);
        }

        [Fact]
        public void OnlyAStaticGridThatIsLeftMakesThePieceStatic()
        {
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid().Armor(0, 0, 0)
                .Grid(isStatic: true).Block("CargoContainer", "X", 0, 0, 0),
                null, Rule(type: "CargoContainer"));

            Assert.False(piece.HasStatic);
        }

        [Fact]
        public void RemovingEveryBlockIsAnError()
        {
            Assert.Null(Measure(Yard(), null, Rule(type: "CubeBlock"), Rule(type: "CargoContainer"), Rule(type: "RemoteControl")));
            Assert.Equal("its processing rules remove every block of the prefab", _problems.Single().Text);
            Assert.True(_problems[0].IsError);
        }

        // ---- The blocks to clear ----

        [Fact]
        public void ABlockTwoRulesMatchIsClearedOnce()
        {
            PieceMeasure piece = MeasureBoth(Yard(), new RemoveBlocksRule[0], Clear(name: "Loot"), Clear(type: "CargoContainer"));

            Assert.Equal(new[] { 1, 2, 3 }, piece.Grids[0].Cleared);
            Assert.Equal(new[] { 1 }, piece.Grids[1].Cleared);
        }

        [Fact]
        public void ABlockThatIsRemovedIsNotCleared()
        {
            PieceMeasure piece = MeasureBoth(Yard(), new[] { Rule(type: "RemoteControl") }, Clear(name: "Loot"));

            Assert.Equal(new[] { 3 }, piece.Grids[0].Removed);
            Assert.Equal(new[] { 1, 2 }, piece.Grids[0].Cleared);
        }

        [Fact]
        public void TheBlocksToClearAreListedByGridInTheOrderOfTheFile()
        {
            // The rules name the blocks in another order than the file has them.
            PieceMeasure piece = MeasureBoth(Yard(), new RemoveBlocksRule[0], Clear(type: "RemoteControl"), Clear(name: "Spare"), Clear(type: "CargoContainer"), Clear(type: "CubeBlock"));

            Assert.Equal(new[] { 0, 1, 2, 3 }, piece.Grids[0].Cleared);
            Assert.Equal(new[] { 0, 1 }, piece.Grids[1].Cleared);
        }

        [Fact]
        public void AGridThatIsNotSpawnedHasNoBlocksToClear()
        {
            // The first grid loses its armour and keeps only a block the game doesn't know,
            // which the rule matches: the grid is not spawned, so nothing of it is cleared.
            PieceMeasure piece = MeasureBoth(new PrefabBuilder("P")
                .Grid(isStatic: true).Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false)
                .Grid(isStatic: true, saved: MatrixD.CreateTranslation(50, 0, 0)).Block("CargoContainer", "X", 0, 0, 0).Armor(1, 0, 0),
                new[] { Rule(type: "CubeBlock") }, Clear());

            Assert.Equal(0, piece.Grids[0].Blocks);
            Assert.Equal(new[] { 0, 1 }, piece.Grids[0].Removed);
            Assert.Empty(piece.Grids[0].Cleared);
            Assert.Equal(new[] { 0 }, piece.Grids[1].Cleared);
        }

        [Fact]
        public void ABlockTheGameDoesNotKnowIsClearedToo()
        {
            // It stays in the data the grid is made from, and the game drops it there.
            PieceMeasure piece = MeasureBoth(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Block("Modded", "Thing", 1, 0, 0, b => b.Known = false),
                new RemoveBlocksRule[0], Clear(type: "Modded"));

            Assert.Equal(new[] { 1 }, piece.Grids[0].Cleared);
        }

        [Fact]
        public void ClearingChangesNothingElseOfTheMeasureBoth()
        {
            PieceMeasure without = MeasureBoth(Yard(), new[] { Rule(type: "RemoteControl") });
            PieceMeasure with = MeasureBoth(Yard(), new[] { Rule(type: "RemoteControl") }, Clear());

            Assert.Empty(_problems);
            Assert.Equal(without.Blocks, with.Blocks);
            Assert.Equal(without.Box, with.Box);
            Assert.Equal(without.MeasuredBox, with.MeasuredBox);
            Assert.Equal(without.BlockTypes, with.BlockTypes);
            Assert.Equal(without.Source, with.Source);
            Assert.Equal(without.Grids.Select(g => g.Removed.Count), with.Grids.Select(g => g.Removed.Count));
            Assert.Equal(without.Grids.Select(g => g.Blocks), with.Grids.Select(g => g.Blocks));
            Assert.Equal(without.Grids.Select(g => g.ToPiece), with.Grids.Select(g => g.ToPiece));
            Assert.Equal(without.Grids.Select(g => g.Ownable), with.Grids.Select(g => g.Ownable));
            Assert.All(without.Grids, g => Assert.Empty(g.Cleared));
            Assert.Equal(new[] { 0, 1, 2 }, with.Grids[0].Cleared);
        }

        // ---- Links, as the piece will spawn ----

        [Fact]
        public void ALinkWhoseHolderOrTopIsRemovedIsNoLink()
        {
            PrefabBuilder joined = new PrefabBuilder("P").Grid(isStatic: true).Armor(0, 0, 0).Grid().Armor(0, 0, 0).Link(0, 1);

            Assert.Equal(new[] { -1, 0 }, Measure(joined, null).Grids.Select(g => g.Parent));
            Assert.Equal(new[] { -1, -1 }, Measure(joined, null, Rule(type: "MotorStator")).Grids.Select(g => g.Parent));
            Assert.Equal(new[] { -1, -1 }, Measure(joined, null, Rule(type: "MotorRotor")).Grids.Select(g => g.Parent));
        }

        [Fact]
        public void ForceStaticTakesTheBaseThatIsLeft()
        {
            // Two grids that are not joined; processing empties the first.
            PieceMeasure piece = Measure(new PrefabBuilder("P")
                .Grid().Block("CargoContainer", "X", 0, 0, 0)
                .Grid().Armor(0, 0, 0),
                new StructureDef { ForceStatic = true }, Rule(type: "CargoContainer"));

            Assert.Empty(_problems);
            Assert.Equal(new[] { false, true }, piece.Grids.Select(g => g.Static));
            Assert.True(piece.HasStatic);
        }

        [Fact]
        public void ForceStaticOnAPrefabThatProcessingCutsInTwoIsAnError()
        {
            Assert.Null(Measure(new PrefabBuilder("P").Grid().Armor(0, 0, 0).Grid().Armor(0, 0, 0).Link(0, 1),
                new StructureDef { ForceStatic = true }, Rule(type: "MotorStator")));
            Assert.StartsWith("ForceStatic: the prefab has 2 grids that no other grid holds once its processing rules are applied, so", _problems.Single().Text);
        }

        [Fact]
        public void WhenTheFirstOfTwoHoldersIsRemovedTheSecondHolds()
        {
            // Grids 0 and 1 both hold grid 2; the first link in the file counts until its holder is gone.
            PrefabData prefab = new PrefabBuilder("P").Grid().Armor(0, 0, 0).Grid().Armor(0, 0, 0).Grid().Armor(0, 0, 0)
                .Link(0, 2).Link(1, 2, new Vector3I(0, 2, 0), new Vector3I(0, 3, 0)).Build();
            Assert.Equal(new[] { -1, -1, 0 }, GridLinks.Parents(prefab));

            var removed = new List<ICollection<int>> { new HashSet<int> { 1 }, new HashSet<int>(), new HashSet<int>() };

            Assert.Equal(new[] { -1, -1, 1 }, GridLinks.Parents(prefab, removed));
            Assert.Equal(-1, GridLinks.Base(prefab, removed));
        }

        [Fact]
        public void ARingIsCutAtTheLinkThatIsLeft()
        {
            // 0 holds 1 and 1 holds 0: the second link closes the ring and is ignored, unless the first is removed.
            PrefabData prefab = new PrefabBuilder("P").Grid().Armor(0, 0, 0).Grid().Armor(0, 0, 0)
                .Link(0, 1).Link(1, 0, new Vector3I(0, 2, 0), new Vector3I(0, 3, 0)).Build();
            Assert.Equal(new[] { -1, 0 }, GridLinks.Parents(prefab));

            var removed = new List<ICollection<int>> { new HashSet<int> { 1 }, new HashSet<int>() };

            Assert.Equal(new[] { 1, -1 }, GridLinks.Parents(prefab, removed));
            Assert.Equal(1, GridLinks.Base(prefab, removed));
        }
    }
}
