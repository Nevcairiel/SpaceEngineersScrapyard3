using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class RowLayoutTests
    {
        private readonly PlanContent _content = new PlanContent();
        private readonly List<StructureDef> _structures = new List<StructureDef>();

        // Box pivots are in the middle.
        private void Add(string file, string id, float width, float length)
        {
            StructureDef structure = _content.Structure(id, PlanBuilder.Box(width, 4, length).Static());
            structure.File = file;
            _structures.Add(structure);
        }

        private static RowLayout Laid(IList<StructureDef> structures, Func<StructureDef, Vector2D, string> stand)
        {
            var layout = new RowLayout(structures, (index, spot) => stand(structures[index], spot));
            int steps = 0;
            while (layout.Step())
                Assert.True(++steps < 100000, "the layout has no end");
            return layout;
        }

        private RowLayout Laid(Func<StructureDef, Vector2D, string> stand = null)
        {
            return Laid(_structures, stand ?? ((structure, spot) => null));
        }

        // "row.number id x y" for each piece that stands.
        private static string[] Print(RowLayout layout)
        {
            return layout.Placed.Select(piece => FormattableString.Invariant($"{piece.Row}.{piece.Number} {piece.Structure.Id} {piece.Spot.X} {piece.Spot.Y}")).ToArray();
        }

        [Fact]
        public void PiecesStandSideBySideWithTheirFrontsInLine()
        {
            Add("A.xml", "Wide", 20, 10);
            Add("A.xml", "Deep", 10, 30);
            Add("A.xml", "Small", 4, 4);

            // 15 m between their sides, and every front at y = 0.
            Assert.Equal(new[] { "1.1 Wide 10 -5", "1.2 Deep 40 -15", "1.3 Small 62 -2" }, Print(Laid()));
        }

        // By the engine's own footprints, for pieces that look along +Y and have their pivot off the middle.
        [Fact]
        public void TheGroundTheyCoverIsInLineToo()
        {
            foreach (Vector2 pivot in new[] { new Vector2(3, 4), new Vector2(-6, -2) })
            {
                StructureDef structure = _content.Structure("P" + pivot.X, PlanBuilder.Box(20, 4, 10).Static().PivotAt(pivot.X, pivot.Y));
                structure.File = "A.xml";
                _structures.Add(structure);
            }

            MapRect[] covered = Laid().Placed.Select(piece => PieceStand.FootprintAt(piece.Structure, piece.Spot, Math.PI)).ToArray();

            Assert.Equal(new[] { 0.0, 0 }, covered.Select(rect => Math.Round(rect.Extent(Vector2D.Zero, new Vector2D(0, 1)), 3)));
            Assert.Equal(new[] { 0.0, -35 }, covered.Select(rect => Math.Round(rect.Extent(Vector2D.Zero, new Vector2D(-1, 0)), 3)));
            Assert.Equal(15, MapRect.Gap(covered[0], covered[1]), 3);
        }

        [Fact]
        public void EachFileStartsARow()
        {
            Add("A.xml", "Wide", 20, 10);
            Add("A.xml", "Deep", 10, 30);
            Add("B.xml", "Small", 4, 4);

            RowLayout layout = Laid();

            // 30 m behind the back of the deepest piece of the row before.
            Assert.Equal("2.1 Small 2 -62", Print(layout).Last());
            Assert.Equal(2, layout.Rows);
        }

        [Fact]
        public void AFullRowGoesOnInTheNext()
        {
            for (int i = 0; i < 5; i++)
                Add("A.xml", "P" + i, 100, 10);

            // Three of 100 m and their gaps take 330 m, and a fourth would end at 445 m.
            Assert.Equal(new[] { "1.1 P0 50 -5", "1.2 P1 165 -5", "1.3 P2 280 -5", "2.1 P3 50 -45", "2.2 P4 165 -45" }, Print(Laid()));
        }

        [Fact]
        public void APieceMovesAlongItsRowToWhereItCanStand()
        {
            Add("A.xml", "P", 10, 10);
            Add("A.xml", "Q", 10, 10);

            Assert.Equal(new[] { "1.1 P 20 -5", "1.2 Q 45 -5" }, Print(Laid((structure, spot) => spot.X < 17 ? "steep" : null)));
        }

        [Fact]
        public void APieceThatFindsNoSpotInTheRestOfItsRowIsTriedInAWholeOne()
        {
            Add("A.xml", "P", 200, 10);
            Add("A.xml", "Q", 10, 10);

            // Q can only stand at the start of a row.
            Assert.Equal(new[] { "1.1 P 100 -5", "2.1 Q 5 -45" }, Print(Laid((structure, spot) => structure.Id == "Q" && spot.X > 10 ? "steep" : null)));
        }

        [Fact]
        public void APieceThatStandsNowhereIsNamedAndTheOthersGoOn()
        {
            Add("A.xml", "P", 10, 10);
            Add("A.xml", "Q", 10, 10);
            Add("A.xml", "R", 10, 10);

            RowLayout layout = Laid((structure, spot) => structure.Id == "Q" ? "slope 20" : null);

            // R takes the row that Q was tried in.
            Assert.Equal(new[] { "1.1 P 5 -5", "2.1 R 5 -45" }, Print(layout));
            KeyValuePair<StructureDef, string> missing = Assert.Single(layout.Missing);
            Assert.Equal("Q", missing.Key.Id);
            Assert.Equal("slope 20", missing.Value);
        }

        [Fact]
        public void AnEmptyLastRowIsNotCounted()
        {
            Add("A.xml", "P", 10, 10);
            Add("B.xml", "Q", 10, 10);

            Assert.Equal(1, Laid((structure, spot) => structure.Id == "Q" ? "steep" : null).Rows);
        }

        [Fact]
        public void APieceLongerThanARowIsTriedOnce()
        {
            Add("A.xml", "P", 500, 10);

            Assert.Equal(new[] { "1.1 P 250 -5" }, Print(Laid()));
            Assert.Single(Laid((structure, spot) => "steep").Missing);
        }
    }
}
