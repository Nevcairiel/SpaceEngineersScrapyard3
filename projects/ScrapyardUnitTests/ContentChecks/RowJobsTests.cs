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
    public class RowJobsTests
    {
        private readonly PlanContent _content = new PlanContent();

        [Fact]
        public void EachStructureComesOnceAndTheSlotsTakeTurns()
        {
            var structures = new List<StructureDef>();
            foreach (string id in new[] { "Car", "Van", "Truck" })
                _content.Structure(id);
            _content.Pool("Vehicles", 5, PlanContent.Entry("Car"), PlanContent.Entry("Van"), PlanContent.Entry("Truck"));
            _content.Pool("Empty", 1);
            structures.Add(_content.Structure("Shed", null, PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0), chance: 0)));
            structures.Add(_content.Structure("Silo", null, PlanContent.Slot("Empty", PlanContent.Pinned(0, 1, 0))));
            structures.Add(_content.Structure("Deck", null,
                PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0)), PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 5))));
            structures.Add(_content.Structure("Barn", null, PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0))));

            List<CheckJob> jobs = CheckJobs.ForRows(_content.Registry, structures, PlanContent.EarthLike);

            Assert.Equal(new[] { "Shed: Car", "Silo: ", "Deck: Van Truck", "Barn: Car" },
                jobs.Select(job => job.Structure.Id + ": " + string.Join(" ", job.Rolled.Anchor.Pieces.Single().Slots.Select(slot => slot.Pieces.Single().Structure.Id))));
        }

        [Fact]
        public void APoseIsARowPieceOfItsOwnAndTakesATurn()
        {
            StructureDef truck = _content.Posed("Truck", new PoseDef { Weight = 1 }, new PoseDef { Roll = 90, Weight = 1 });
            PinnedPlacement pin = PlanContent.Pinned(0, 1, 0);
            pin.Yaws = new List<float> { 0, 180 };
            var structures = new List<StructureDef> { truck, truck.Poses[1].Structure };
            foreach (string id in new[] { "Shed", "Barn" })
                structures.Add(_content.Structure(id, null, PlanContent.Slot("Truck", pin)));

            List<CheckJob> jobs = CheckJobs.ForRows(_content.Registry, structures, PlanContent.EarthLike);

            Assert.Equal(structures, jobs.Select(job => job.Rolled.Anchor.Pieces.Single().Structure));
            Assert.Equal(new[] { "", ", pose 2" }, jobs.Skip(2).Select(job => job.Rolled.Anchor.Pieces.Single().Slots.Single().Pieces.Single().Structure.PoseText));
        }

        [Fact]
        public void TheSeedTurnsTheAnchorToTheHeading()
        {
            StructureDef silo = _content.Structure("Silo");
            for (int degrees = 0; degrees < 360; degrees++)
            {
                double heading = degrees * Math.PI / 180;
                CheckJob job = CheckJobs.ForRows(_content.Registry, new[] { silo }, PlanContent.EarthLike).Single();
                job.Rolled.PlanSeed = RowHeadings.SeedFor(heading);
                var planning = new PlanJob(job.Rolled, new FlatTerrain(), new Vector3D(10, 20, 30));

                Assert.Equal(PlanState.Planned, planning.Step(int.MaxValue));
                Assert.True(RowHeadings.Near(heading, planning.Plan.Pieces[0].Heading), degrees + "° became " + planning.Plan.Pieces[0].Heading * 180 / Math.PI);
            }
        }

        [Theory]
        [InlineData(10, 10.4, true)]
        [InlineData(359.8, 0.1, true)]
        [InlineData(0.1, 359.8, true)]
        [InlineData(10, 11, false)]
        [InlineData(10, 190, false)]
        public void NearIsWithinHalfADegreeAllTheWayRound(double a, double b, bool near)
        {
            Assert.Equal(near, RowHeadings.Near(a * Math.PI / 180, b * Math.PI / 180));
        }
    }
}
