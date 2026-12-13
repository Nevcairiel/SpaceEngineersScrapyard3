using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    public class ThemePickTests
    {
        private readonly PlanContent _content = new PlanContent();

        private ThemeDef Theme(PlanContent content, string id, float weight, ConditionSet conditions = null)
        {
            ThemeDef theme = content.Theme(id, PlanContent.Slot("Anchor"));
            theme.Weight = weight;
            theme.Conditions = conditions;
            return theme;
        }

        private ThemeDef Theme(string id, float weight, ConditionSet conditions = null)
        {
            return Theme(_content, id, weight, conditions);
        }

        // A generator whose every draw is the same number, for the ends of the range.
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

        [Fact]
        public void AThemeForAnotherPlanetIsNeverPicked()
        {
            Theme("Lunar", 100, PlanContent.Only("Moon"));
            ThemeDef earthly = Theme("Farm", 1);
            var random = new Random(5);

            for (int i = 0; i < 1000; i++)
                Assert.Same(earthly, ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null));
        }

        [Fact]
        public void TheWeightsGiveTheShares()
        {
            ThemeDef one = Theme("One", 1);
            ThemeDef three = Theme("Three", 3);
            var random = new Random(11);

            int ones = 0;
            int threes = 0;
            for (int i = 0; i < 10000; i++)
            {
                ThemeDef picked = ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null);
                if (picked == one)
                    ones++;
                else if (picked == three)
                    threes++;
            }

            Assert.Equal(10000, ones + threes);
            // 2500 expected, with a standard deviation of about 43.
            Assert.InRange(ones, 2200, 2800);
        }

        [Fact]
        public void TheOrderOfTheRegistryDoesNotMatter()
        {
            var forward = new PlanContent();
            Theme(forward, "Alpha", 1);
            Theme(forward, "Beta", 2);
            Theme(forward, "Gamma", 3);
            var backward = new PlanContent();
            Theme(backward, "Gamma", 3);
            Theme(backward, "Beta", 2);
            Theme(backward, "Alpha", 1);
            var first = new Random(3);
            var second = new Random(3);

            for (int i = 0; i < 1000; i++)
            {
                ThemeDef a = ThemePick.From(forward.Registry, PlanContent.EarthLike, first, null);
                ThemeDef b = ThemePick.From(backward.Registry, PlanContent.EarthLike, second, null);
                Assert.Equal(a.Key, b.Key);
            }
        }

        // A theme of weight 2^60 under the first key, 200 of weight 1 after it, and one of
        // weight 1 under the last key.
        private void Uneven(PlanContent content, bool smallFirst)
        {
            const float big = 1152921504606846976f;
            if (!smallFirst)
                Theme(content, "A", big);
            for (int i = 0; i < 200; i++)
                Theme(content, "B" + i.ToString("000"), 1);
            if (smallFirst)
                Theme(content, "A", big);
            Theme(content, "C", 1);
        }

        [Fact]
        public void TheSumOfTheWeightsDoesNotDependOnTheRegistrysOrder()
        {
            // Added to 2^60 one by one, each weight of 1 is lost to rounding: a sum in that
            // order is 2^60. The 200 added first make 200, which rounds 2^60 + 200 up to the
            // next double, 2^60 + 256. Drawn at the top of the range, 2^60 - 128 is under the
            // first theme's share, 2^60 + 128 - a little rounds to 2^60, which is past it and
            // past every later one: the last theme.
            var bigFirst = new PlanContent();
            Uneven(bigFirst, false);
            var smallFirst = new PlanContent();
            Uneven(smallFirst, true);
            const double top = 0.99999999999999989;

            ThemeDef a = ThemePick.From(bigFirst.Registry, PlanContent.EarthLike, new FixedRandom(top), null);
            ThemeDef b = ThemePick.From(smallFirst.Registry, PlanContent.EarthLike, new FixedRandom(top), null);

            Assert.Equal(PlanContent.Key("A"), a.Key);
            Assert.Equal(a.Key, b.Key);
        }

        [Fact]
        public void AThemeLeftOutIsNeverPicked()
        {
            ThemeDef farm = Theme("Farm", 100);
            ThemeDef camp = Theme("Camp", 1);
            var random = new Random(9);
            var without = new HashSet<string> { farm.Key };

            for (int i = 0; i < 1000; i++)
                Assert.Same(camp, ThemePick.From(_content.Registry, PlanContent.EarthLike, random, without));
        }

        [Fact]
        public void NothingLeftGivesNullAndDrawsNothing()
        {
            ThemeDef farm = Theme("Farm", 1);
            Theme("Lunar", 1, PlanContent.Only("Moon"));
            var random = new Random(21);

            Assert.Null(ThemePick.From(_content.Registry, PlanContent.EarthLike, random, new List<string> { farm.Key }));

            Assert.Equal(new Random(21).NextDouble(), random.NextDouble());
        }

        [Fact]
        public void AnEmptyRegistryGivesNullAndDrawsNothing()
        {
            var random = new Random(21);

            Assert.Null(ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null));

            Assert.Equal(new Random(21).NextDouble(), random.NextDouble());
        }

        [Fact]
        public void APickDrawsOnce()
        {
            Theme("Farm", 1);
            Theme("Camp", 2);
            var random = new Random(21);
            var fresh = new Random(21);
            fresh.NextDouble();

            ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null);

            Assert.Equal(fresh.NextDouble(), random.NextDouble());
        }

        [Fact]
        public void ASingleThemeStillTakesItsDraw()
        {
            ThemeDef farm = Theme("Farm", 1);
            var random = new Random(21);
            var fresh = new Random(21);
            fresh.NextDouble();

            Assert.Same(farm, ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null));

            Assert.Equal(fresh.NextDouble(), random.NextDouble());
        }

        [Fact]
        public void AWeightOfZeroIsNeverPicked()
        {
            Theme("Never", 0);
            ThemeDef farm = Theme("Farm", 1);
            var random = new Random(4);

            for (int i = 0; i < 1000; i++)
                Assert.Same(farm, ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null));
        }

        [Fact]
        public void ANegativeWeightOrNoNumberIsNeverPicked()
        {
            Theme("Negative", -5);
            Theme("NoNumber", float.NaN);
            ThemeDef farm = Theme("Farm", 1);
            var random = new Random(4);

            for (int i = 0; i < 1000; i++)
                Assert.Same(farm, ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null));
        }

        [Fact]
        public void OnlyWeightsOfZeroGiveNullAndDrawNothing()
        {
            Theme("Never", 0);
            Theme("Negative", -1);
            var random = new Random(21);

            Assert.Null(ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null));

            Assert.Equal(new Random(21).NextDouble(), random.NextDouble());
        }

        [Fact]
        public void TheLowestDrawFallsOnTheFirstKey()
        {
            Theme("Beta", 1);
            ThemeDef alpha = Theme("Alpha", 1);

            Assert.Same(alpha, ThemePick.From(_content.Registry, PlanContent.EarthLike, new FixedRandom(0), null));
        }

        [Fact]
        public void ADrawExactlyAtTheEndOfAThemesShareFallsOnTheNext()
        {
            // Weights 1 and 3: a quarter of the range is exactly the first one's share.
            Theme("Alpha", 1);
            ThemeDef beta = Theme("Beta", 3);

            Assert.Same(beta, ThemePick.From(_content.Registry, PlanContent.EarthLike, new FixedRandom(0.25), null));
        }

        [Fact]
        public void TheTopOfTheRangeFallsOnTheLastKey()
        {
            // System.Random gives less than 1; the walk must not run past the last theme
            // whatever the rounding of the sum.
            ThemeDef gamma = Theme("Gamma", 0.3f);
            Theme("Alpha", 0.1f);
            Theme("Beta", 0.7f);

            Assert.Same(gamma, ThemePick.From(_content.Registry, PlanContent.EarthLike, new FixedRandom(1), null));
            Assert.Same(gamma, ThemePick.From(_content.Registry, PlanContent.EarthLike, new FixedRandom(0.99999999999999989), null));
        }

        // --- the draw of a placement job ----------------------------------------------------

        [Fact]
        public void ADrawGathersThePlanetsThemesInKeyOrderAndDropsWhatItIsTold()
        {
            Theme("Lunar", 100, PlanContent.Only("Moon"));
            Theme("Nothing", 0);
            ThemeDef beta = Theme("Beta", 1);
            ThemeDef alpha = Theme("Alpha", 1);
            var draw = new ThemeDraw(_content.Registry, PlanContent.EarthLike);

            Assert.Equal(2, draw.Count);
            Assert.Same(alpha, draw.Next(new FixedRandom(0)));
            draw.Drop(alpha);
            draw.Drop(alpha);
            Assert.Equal(1, draw.Count);
            Assert.Same(beta, draw.Next(new FixedRandom(0)));
            draw.Drop(beta);
            Assert.Equal(0, draw.Count);

            var random = new DirectorTests.CountingRandom(3);
            Assert.Null(draw.Next(random));
            Assert.Equal(0, random.Draws);
        }

        [Fact]
        public void ADrawKeepsTheThemesItGatheredWhenTheRegistryChangesAfterwards()
        {
            // Gathered once: a theme taken out of the registry afterwards can still be
            // drawn, and one put in afterwards, first in key order and heavy, is not.
            ThemeDef beta = Theme("Beta", 1);
            ThemeDef alpha = Theme("Alpha", 1);
            var draw = new ThemeDraw(_content.Registry, PlanContent.EarthLike);

            _content.Registry.Themes.Remove(beta.Key);
            Theme("Aardvark", 100);

            Assert.Equal(2, draw.Count);
            Assert.Same(alpha, draw.Next(new FixedRandom(0)));
            draw.Drop(alpha);
            Assert.Same(beta, draw.Next(new FixedRandom(0)));
            Assert.Same(beta, draw.Next(new FixedRandom(0.99)));
        }
    }
}
