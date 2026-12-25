using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Tests.Content;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class LineJoinsTests : PlanJobTestBase
    {
        private readonly SlotDef _fence;

        public LineJoinsTests()
        {
            Content.Structure("Post", PlanBuilder.Box(1, 3, 1).Static());
            Content.Structure("Panel", PlanBuilder.Box(5, 2, 0.5f).Static());
            _fence = Row("Panel", Around(90), 3);
        }

        private static void Joins(LineJoins line, double[] steps, double[] holes)
        {
            Assert.Equal(steps.Length, line.Steps.Count);
            Assert.Equal(holes.Length, line.Holes.Count);
            for (int i = 0; i < steps.Length; i++)
                Assert.Equal(steps[i], line.Steps[i], 6);
            for (int i = 0; i < holes.Length; i++)
                Assert.Equal(holes[i], line.Holes[i], 6);
        }

        // Lifts a piece of a plan along its up.
        private static void Lift(PlannedPiece piece, double by)
        {
            MatrixD world = piece.World;
            world.Translation += world.Up * by;
            piece.World = world;
        }

        [Fact]
        public void ALineOnLevelGroundHasNoStepsAndNoHoles()
        {
            LineJoins line = Assert.Single(LineJoins.Of(Plan(Theme("Post", _fence), 1)));

            Assert.Equal(_fence.Ref, line.Ref);
            Assert.Equal(0, line.Parent);
            Assert.Equal(3, line.Pieces);
            Joins(line, new[] { 0.0, 0 }, new[] { 0.0, 0 });
        }

        [Fact]
        public void AStepIsTheLaterPieceOverTheEarlier()
        {
            ClusterPlan plan = Plan(Theme("Post", _fence), 1);
            Lift(plan.Pieces[2], 0.5);

            Joins(LineJoins.Of(plan)[0], new[] { 0.5, -0.5 }, new[] { 0.0, 0 });
        }

        [Fact]
        public void APieceThatIsMissingLeavesAHoleOfItsLength()
        {
            ClusterPlan plan = Plan(Theme("Post", _fence), 1);
            Lift(plan.Pieces[3], 0.5);
            plan.Pieces.RemoveAt(2);

            LineJoins line = LineJoins.Of(plan)[0];
            Assert.Equal(2, line.Pieces);
            Joins(line, new[] { 0.5 }, new[] { 5.0 });
        }

        [Fact]
        public void ALineFromAnOffsetIsJoinedToItsParent()
        {
            Content.Structure("Gate", PlanBuilder.Box(5, 2, 0.5f).Static());
            ClusterPlan plan = Plan(Theme("Gate", Row("Panel", From(6, 0, 0, 90), 2)), 1);
            Lift(plan.Pieces[0], 1);

            LineJoins line = LineJoins.Of(plan)[0];
            Assert.Equal(2, line.Pieces);
            Joins(line, new[] { -1.0, 0 }, new[] { 1.0, 0 });
        }

        [Fact]
        public void AnAnchorsLineHasNoParent()
        {
            ThemeDef theme = Content.Theme("Fence", PlanContent.Slot("Panel", PlanContent.AnchorLine(2, 2), 3, 3));

            LineJoins line = Assert.Single(LineJoins.Of(Plan(theme, 1)));
            Assert.Equal(-1, line.Parent);
            Assert.Equal(3, line.Pieces);
            Joins(line, new[] { 0.0, 0 }, new[] { 2.0, 2 });
        }

        [Fact]
        public void EachLineIsToldByItself()
        {
            ClusterPlan plan = Plan(Theme("Post", _fence, Row("Panel", Around(90), 2), PlanContent.Slot("Post", PlanContent.Scatter(30, 40))), 1);

            List<LineJoins> lines = LineJoins.Of(plan);
            Assert.Equal(new[] { 3, 2 }, new[] { lines[0].Pieces, lines[1].Pieces });
            Assert.Equal(2, lines.Count);
        }

        [Fact]
        public void ThePlanetsCurveIsNoStep()
        {
            // Two pieces at one height, a tenth of a radian apart on a small planet.
            var pieces = new List<PlannedPiece>();
            foreach (double angle in new[] { 0, 0.1 })
            {
                var up = new Vector3D(Math.Sin(angle), Math.Cos(angle), 0);
                pieces.Add(new PlannedPiece
                {
                    Slot = _fence,
                    Structure = Content.Registry.Structures[PlanContent.Key("Panel")],
                    World = MatrixD.CreateWorld(up * 100, Vector3D.Forward, up),
                    Footprint = new MapRect(new Vector2D(angle * 100, 0), new Vector2D(2.5, 0.25), 0),
                    Line = 0,
                });
            }

            var plan = new ClusterPlan();
            plan.Pieces.AddRange(pieces);
            Joins(LineJoins.Of(plan)[0], new[] { 0.0 }, new[] { 5.0 });
        }
    }
}
