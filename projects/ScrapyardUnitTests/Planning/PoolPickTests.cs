using System;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    public class PoolPickTests
    {
        private readonly PlanContent _content = new PlanContent();

        public PoolPickTests()
        {
            _content.Structure("A");
            _content.Structure("B");
            _content.Structure("C");
            _content.Structure("D");
        }

        private sealed class CountingRandom : Random
        {
            public int Draws;

            public CountingRandom(int seed) : base(seed)
            {
            }

            public override double NextDouble()
            {
                Draws++;
                return base.NextDouble();
            }
        }

        private sealed class FixedRandom : Random
        {
            private readonly double _value;

            public FixedRandom(double value)
            {
                _value = value;
            }

            public override double NextDouble()
            {
                return _value;
            }
        }

        private string Pick(string id, Random random, bool mustGive = false, PlanetInfo planet = null)
        {
            StructureDef structure = PoolPick.From(_content.Registry, PlanContent.Key(id), planet ?? PlanContent.EarthLike, random, mustGive);
            return structure == null ? null : structure.Id;
        }

        // How often each id comes of 4000 picks, in percent; "" stands for nothing.
        private double Share(string pool, string id, bool mustGive = false)
        {
            var random = new Random(7);
            int hits = 0;
            for (int i = 0; i < 4000; i++)
            {
                if ((Pick(pool, random, mustGive) ?? "") == id)
                    hits++;
            }

            return hits / 40.0;
        }

        private double WeightOf(PoolEntry entry, bool mustGive = false, PlanetInfo planet = null)
        {
            return PoolPick.WeightOf(_content.Registry, entry, planet ?? PlanContent.EarthLike, mustGive);
        }

        private bool CanGive(string id, PlanetInfo planet = null)
        {
            return PoolPick.CanGive(_content.Registry, PlanContent.Key(id), planet ?? PlanContent.EarthLike);
        }

        [Fact]
        public void AStructureKeyGivesTheStructureWithoutADraw()
        {
            var random = new CountingRandom(1);

            Assert.Equal("A", Pick("A", random));
            Assert.Equal(0, random.Draws);
            Assert.True(CanGive("A"));
        }

        [Fact]
        public void AKeyOfNothingGivesNothing()
        {
            Assert.Null(Pick("Missing", new Random(1), mustGive: true));
            Assert.False(CanGive("Missing"));
        }

        [Fact]
        public void EntriesAreDrawnByTheirWeights()
        {
            _content.Pool("P", 0, PlanContent.Entry("A", 1), PlanContent.Entry("B", 3));

            Assert.InRange(Share("P", "A"), 22, 28);
            Assert.InRange(Share("P", "B"), 72, 78);
        }

        [Fact]
        public void NothingIsDrawnByItsWeight()
        {
            _content.Pool("P", 2, PlanContent.Entry("A", 1), PlanContent.Entry("B", 1));

            Assert.InRange(Share("P", ""), 47, 53);
            Assert.InRange(Share("P", "A"), 22, 28);
        }

        [Fact]
        public void AnEntryWhoseConditionsFailIsNeverDrawn()
        {
            _content.Pool("P", 0, PlanContent.Entry("A", 5, PlanContent.Only("Moon")), PlanContent.Entry("B", 1));

            Assert.Equal(100, Share("P", "B"));
            Assert.Equal("A", Pick("P", new FixedRandom(0), planet: PlanContent.Moon));
        }

        [Fact]
        public void AnEntryOfWeightZeroIsNeverDrawn()
        {
            _content.Pool("P", 0, PlanContent.Entry("A", 0), PlanContent.Entry("B", 1));

            Assert.Equal(100, Share("P", "B"));
        }

        [Fact]
        public void AnEntryThatNamesAPoolIsDrawnFromThatPool()
        {
            _content.Pool("Inner", 0, PlanContent.Entry("B", 1), PlanContent.Entry("C", 1));
            _content.Pool("P", 0, PlanContent.Entry("A", 1), PlanContent.Entry("Inner", 1));

            Assert.InRange(Share("P", "A"), 47, 53);
            Assert.InRange(Share("P", "B"), 22, 28);
            Assert.InRange(Share("P", "C"), 22, 28);
        }

        [Fact]
        public void APoolWhoseEntriesAllFailGivesNothingAndDrawsNothing()
        {
            _content.Pool("P", 3, PlanContent.Entry("A", 1, PlanContent.Only("Moon")));
            var random = new CountingRandom(1);

            Assert.Null(Pick("P", random));
            Assert.Null(Pick("P", random, mustGive: true));
            Assert.Equal(0, random.Draws);
            Assert.False(CanGive("P"));
            Assert.True(CanGive("P", PlanContent.Moon));
        }

        [Fact]
        public void APickThatMustGiveNeverGivesNothing()
        {
            _content.Pool("Inner", 5, PlanContent.Entry("B", 1));
            _content.Pool("P", 5, PlanContent.Entry("A", 1), PlanContent.Entry("Inner", 1));
            var random = new Random(3);

            for (int i = 0; i < 1000; i++)
                Assert.NotNull(Pick("P", random, mustGive: true));

            // And the shares are those of the entries among themselves.
            Assert.InRange(Share("P", "A", mustGive: true), 47, 53);
        }

        [Fact]
        public void APoolThatOnlyNamesAPoolWithNothingToGiveCanGiveNothing()
        {
            _content.Pool("Inner", 0, PlanContent.Entry("A", 1, PlanContent.Only("Moon")));
            _content.Pool("P", 0, PlanContent.Entry("Inner", 1));

            Assert.False(CanGive("P"));
            Assert.Null(Pick("P", new Random(1), mustGive: true));
        }

        [Fact]
        public void AnEntryNamingAPoolWithNothingToGiveIsPassedOver()
        {
            // "Empty" could only add to the share of nothing; the others keep their shares.
            _content.Pool("Empty", 1, PlanContent.Entry("A", 1, PlanContent.Only("Moon")));
            _content.Pool("P", 0, PlanContent.Entry("Empty", 6), PlanContent.Entry("B", 1), PlanContent.Entry("C", 3));

            Assert.Equal(0, Share("P", ""));
            Assert.InRange(Share("P", "B"), 22, 28);
            Assert.InRange(Share("P", "C"), 72, 78);
        }

        [Theory]
        [InlineData(0.0, "A")]
        [InlineData(0.2499, "A")]
        [InlineData(0.25, "B")]
        [InlineData(0.4999, "B")]
        [InlineData(0.5, null)]
        [InlineData(0.9999999999999999, null)]
        public void TheEntriesCountInListOrderWithNothingLast(double drawn, string expected)
        {
            _content.Pool("P", 2, PlanContent.Entry("A", 1), PlanContent.Entry("B", 1));

            Assert.Equal(expected, Pick("P", new FixedRandom(drawn)));
        }

        [Fact]
        public void ADrawJustUnderOneGivesTheLastEntry()
        {
            _content.Pool("P", 5, PlanContent.Entry("A", 0.1f), PlanContent.Entry("B", 0.2f), PlanContent.Entry("C", 0.3f));
            var random = new FixedRandom(0.9999999999999999);

            Assert.Equal("C", Pick("P", random, mustGive: true));

            _content.Pool("Q", 0, PlanContent.Entry("A", 0.1f), PlanContent.Entry("B", 0.2f));
            Assert.Equal("B", Pick("Q", random));
        }

        [Fact]
        public void APickDrawsOnceForEachPoolItPassesThrough()
        {
            _content.Pool("One", 0, PlanContent.Entry("A", 1));
            _content.Pool("Outer", 0, PlanContent.Entry("One", 1));
            _content.Pool("None", 4);

            var random = new CountingRandom(1);
            Pick("One", random);
            Assert.Equal(1, random.Draws);

            Pick("Outer", random);
            Assert.Equal(3, random.Draws);

            Pick("None", random);
            Assert.Equal(3, random.Draws);
        }

        [Fact]
        public void APoolOfEntriesOfWeightZeroOnlyGivesNothingAndDrawsNothing()
        {
            _content.Pool("P", 0, PlanContent.Entry("A", 0), PlanContent.Entry("B", 0));
            var random = new CountingRandom(1);

            Assert.Null(Pick("P", random));
            Assert.Null(Pick("P", random, mustGive: true));
            Assert.Equal(0, random.Draws);
            Assert.False(CanGive("P"));
        }

        [Fact]
        public void APoolWithoutAWeightWeighsWhatItsEntriesWeigh()
        {
            _content.Pool("Inner", 0, PlanContent.Entry("B", 1), PlanContent.Entry("C", 3));
            PoolEntry inner = PlanContent.Unweighted("Inner");
            _content.Pool("P", 0, PlanContent.Entry("A", 2), inner);

            Assert.Equal(4, WeightOf(inner));
            Assert.InRange(Share("P", "A"), 30, 37);
            Assert.InRange(Share("P", "B"), 13, 20);
            Assert.InRange(Share("P", "C"), 47, 53);
        }

        [Fact]
        public void AWrittenWeightIsThatOfTheWholePool()
        {
            _content.Pool("Inner", 0, PlanContent.Entry("B", 1), PlanContent.Entry("C", 3));

            Assert.Equal(1, WeightOf(PlanContent.Entry("Inner", 1)));
            Assert.Equal(0, WeightOf(PlanContent.Entry("Inner", 0)));
        }

        [Fact]
        public void TheSumGoesThroughEveryLevel()
        {
            _content.Pool("Core", 2, PlanContent.Entry("A", 1), PlanContent.Entry("B", 2));
            PoolDef middle = _content.Pool("Mid", 0, PlanContent.Entry("C", 1), PlanContent.Unweighted("Core"));
            PoolEntry mid = PlanContent.Unweighted("Mid");
            _content.Pool("P", 0, PlanContent.Entry("D", 2), mid);

            Assert.Equal(6, WeightOf(mid));
            Assert.Equal(4, WeightOf(mid, mustGive: true));

            middle.Entries[1] = PlanContent.Entry("Core", 7);
            Assert.Equal(8, WeightOf(mid));
            Assert.Equal(8, WeightOf(mid, mustGive: true));
        }

        [Fact]
        public void OnlyWhatCanBeDrawnOnThePlanetCounts()
        {
            _content.Pool("Inner", 0, PlanContent.Entry("A", 3, PlanContent.Only("Moon")), PlanContent.Entry("B", 1));
            PoolEntry inner = PlanContent.Unweighted("Inner");
            _content.Pool("P", 0, PlanContent.Entry("C", 1), inner);

            Assert.Equal(1, WeightOf(inner));
            Assert.Equal(4, WeightOf(inner, planet: PlanContent.Moon));
            Assert.Equal(4, PoolPick.WeightOf(_content.Registry, inner, null, false));
        }

        [Fact]
        public void TheInnerNothingCountsUnlessAPieceMustCome()
        {
            _content.Pool("Inner", 2, PlanContent.Entry("B", 1), PlanContent.Entry("C", 1));
            PoolEntry inner = PlanContent.Unweighted("Inner");
            _content.Pool("P", 0, PlanContent.Entry("A", 4), inner);

            Assert.Equal(4, WeightOf(inner));
            Assert.Equal(2, WeightOf(inner, mustGive: true));
            Assert.InRange(Share("P", ""), 22, 28);
            Assert.InRange(Share("P", "A"), 47, 53);
            Assert.InRange(Share("P", "A", mustGive: true), 63, 70);
        }

        [Fact]
        public void APoolWithNothingToGiveWeighsNothing()
        {
            _content.Pool("Inner", 5, PlanContent.Entry("A", 1, PlanContent.Only("Moon")));
            PoolEntry inner = PlanContent.Unweighted("Inner");
            _content.Pool("Mid", 5, inner);
            PoolEntry mid = PlanContent.Unweighted("Mid");
            _content.Pool("P", 0, PlanContent.Entry("B", 1), mid);

            Assert.Equal(0, WeightOf(inner));
            Assert.Equal(0, WeightOf(mid));
            Assert.Equal(100, Share("P", "B"));
        }

        [Theory]
        [InlineData(0.2499, "A")]
        [InlineData(0.25, "B")]
        [InlineData(0.74, "C")]
        [InlineData(0.75, null)]
        public void ASummedWeightKeepsThePlacesInTheList(double drawn, string expected)
        {
            _content.Pool("Inner", 0, PlanContent.Entry("B", 1), PlanContent.Entry("C", 1));
            _content.Pool("P", 1, PlanContent.Entry("A", 1), PlanContent.Unweighted("Inner"));

            Assert.Equal(expected, Pick("P", new FixedRandom(drawn)));
        }

        [Fact]
        public void ASummedWeightTakesNoDrawOfItsOwn()
        {
            _content.Pool("Inner", 0, PlanContent.Entry("B", 1), PlanContent.Entry("C", 1));
            _content.Pool("P", 1, PlanContent.Entry("A", 1), PlanContent.Unweighted("Inner"));

            // The first seed whose pick passes both pools; those before it end at A or at nothing.
            for (int seed = 0; seed < 100; seed++)
            {
                var random = new CountingRandom(seed);
                string id = Pick("P", random);
                if (id != "B" && id != "C")
                    continue;

                Assert.Equal(2, random.Draws);
                return;
            }

            Assert.Fail("No pick passed both pools.");
        }
    }
}
