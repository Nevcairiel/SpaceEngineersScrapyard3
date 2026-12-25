using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Tests.Content;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class CheckPlacesTests
    {
        private static List<CheckPlace> All()
        {
            return Enumerable.Range(0, CheckPlaces.Count).Select(i => CheckPlaces.At(i, CheckPlaces.Count)).ToList();
        }

        [Fact]
        public void EveryDirectionHasLengthOne()
        {
            Assert.Equal(200, CheckPlaces.Count);
            Assert.All(All(), place => Assert.Equal(1, place.Direction.Length(), 12));
            Assert.Equal(1, CheckPlaces.Savannah.Direction.Length(), 12);
        }

        [Fact]
        public void NoneIsNearAnother()
        {
            List<CheckPlace> places = All();
            double nearest = 180;
            for (int a = 0; a < places.Count; a++)
            {
                for (int b = 0; b < a; b++)
                    nearest = Math.Min(nearest, Math.Acos(Vector3D.Dot(places[a].Direction, places[b].Direction)) * 180 / Math.PI);
            }

            Assert.True(nearest >= 5, "two places are " + nearest + "° apart");
        }

        [Fact]
        public void TheyAreAllAroundThePlanet()
        {
            // Every eighth of the planet has its share, 25 of 200.
            List<int> shares = All().GroupBy(place => (place.Direction.X > 0, place.Direction.Y > 0, place.Direction.Z > 0)).Select(eighth => eighth.Count()).ToList();

            Assert.Equal(8, shares.Count);
            Assert.All(shares, share => Assert.InRange(share, 20, 30));
        }

        [Fact]
        public void HeadingsAreDegreesOfOneTurnAndDiffer()
        {
            List<double> headings = All().Select(place => place.Heading).ToList();

            Assert.All(headings, heading => Assert.InRange(heading, 0, 359.99999));
            Assert.Equal(200, headings.Distinct().Count());
        }

        [Fact]
        public void TheyStayTheSame()
        {
            // Pieces.txt names places by their number, and accepted lines rest on the ground there.
            CheckPlace first = CheckPlaces.At(0, 200), later = CheckPlaces.At(17, 200);

            Assert.Equal(0.09987492, first.Direction.X, 7);
            Assert.Equal(0.995, first.Direction.Y, 12);
            Assert.Equal(0, first.Direction.Z);
            Assert.Equal(0, first.Heading);
            Assert.Equal(0.825, later.Direction.Y, 12);
            Assert.Equal(177.63192, later.Heading, 5);
            Assert.Equal(-0.5646501, later.Direction.X, 5);
            Assert.True(later.Direction.Z > 0);
        }
    }
}
