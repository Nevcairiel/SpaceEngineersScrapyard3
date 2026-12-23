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
    public class CheckJobsTests
    {
        private readonly PlanContent _content = new PlanContent();

        private List<CheckJob> For(StructureDef structure)
        {
            return CheckJobs.For(_content.Registry, structure, PlanContent.EarthLike);
        }

        // "slot: piece" for each slot of the anchor, what hangs on the piece in brackets.
        private static string Print(CheckJob job)
        {
            return Print(job.Rolled.Anchor.Pieces.Single());
        }

        private static string Print(RolledPiece piece)
        {
            return piece.Structure.Id + (piece.Slots.Count == 0 ? "" : "[" + string.Join(" ", piece.Slots.Select(slot => Print(slot.Pieces.Single()))) + "]");
        }

        [Fact]
        public void AStructureWithoutSlotsIsOneJob()
        {
            CheckJob job = Assert.Single(For(_content.Structure("Silo")));

            Assert.Equal("Silo", Print(job));
            Assert.Null(job.Candidate);
            Assert.False(job.Steepest);
        }

        [Fact]
        public void EveryPairOfAPinnedSlotAndACandidateIsAJob()
        {
            foreach (string id in new[] { "Car", "Van", "Truck", "Sign", "Lamp" })
                _content.Structure(id);
            _content.Pool("Lorries", 0, PlanContent.Entry("Truck"), PlanContent.Entry("Car"));
            _content.Pool("Vehicles", 5, PlanContent.Entry("Car"), PlanContent.Entry("Van"), PlanContent.Entry("Lorries"));
            StructureDef hangar = _content.Structure("Hangar", null,
                PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0)),
                PlanContent.Slot("Sign", PlanContent.Pinned(5, 0, 0, true)),
                PlanContent.Slot("Lamp", PlanContent.Scatter(1, 2)));

            List<CheckJob> jobs = For(hangar);

            Assert.Equal(new[] { "Hangar[Car Sign Lamp]", "Hangar[Van Sign Lamp]", "Hangar[Truck Sign Lamp]", "Hangar[Car Sign Lamp]" }, jobs.Select(Print));
            Assert.Equal(new[] { "Car", "Van", "Truck", "Sign" }, jobs.Select(job => job.Candidate.Id));
            Assert.Equal(new[] { 0, 0, 0, 1 }, jobs.Select(job => job.Slot));
        }

        [Fact]
        public void WhatOnlyStandsOnAnotherPlanetIsCheckedToo()
        {
            _content.Structure("Rover");
            _content.Pool("OnTheMoon", 0, PlanContent.Entry("Rover", 1, PlanContent.Only("Moon")));
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("OnTheMoon", PlanContent.Pinned(0, 1, 0), conditions: PlanContent.Only("Moon")));

            Assert.Equal("Shed[Rover]", Print(Assert.Single(For(shed))));
        }

        [Fact]
        public void ASlotThatIsRarelyUsedIsUsed()
        {
            _content.Structure("Car");
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Car", PlanContent.Pinned(0, 1, 0), min: 0, max: 0, chance: 0));

            Assert.Equal("Shed[Car]", Print(Assert.Single(For(shed))));
        }

        [Fact]
        public void AnEntryThatIsNeverDrawnIsNoCandidate()
        {
            _content.Structure("Car");
            _content.Structure("Van");
            _content.Pool("Vehicles", 0, PlanContent.Entry("Car", 0), PlanContent.Entry("Van"));
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Vehicles", PlanContent.Pinned(0, 1, 0)));

            Assert.Equal("Shed[Van]", Print(Assert.Single(For(shed))));
        }

        [Fact]
        public void ACandidateBringsItsOwnSlots()
        {
            _content.Structure("Crate");
            _content.Structure("Barrel");
            _content.Pool("Loads", 0, PlanContent.Entry("Crate"), PlanContent.Entry("Barrel"));
            _content.Structure("Truck", null, PlanContent.Slot("Loads", PlanContent.Pinned(0, 1, 0)));
            StructureDef hangar = _content.Structure("Hangar", null, PlanContent.Slot("Truck", PlanContent.Pinned(0, 1, 0)));

            // The other loads are checked with the truck itself.
            Assert.Equal("Hangar[Truck[Crate]]", Print(Assert.Single(For(hangar))));
        }

        [Fact]
        public void APinnedSlotWithNothingToGiveLeavesOneJob()
        {
            _content.Pool("Empty", 1);
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Empty", PlanContent.Pinned(0, 1, 0)));

            CheckJob job = Assert.Single(For(shed));
            Assert.Equal("Shed", Print(job));
            Assert.Equal(-1, job.Slot);
        }

        [Fact]
        public void ALooseStructureIsAlsoWantedOnSteepGround()
        {
            _content.Structure("Crate");
            _content.Structure("Barrel");
            _content.Pool("Empty", 1);
            _content.Pool("Loads", 0, PlanContent.Entry("Crate"), PlanContent.Entry("Barrel"));
            StructureDef truck = _content.Structure("Truck", PlanBuilder.Box(2, 2, 5),
                PlanContent.Slot("Empty", PlanContent.Pinned(0, 1, 0)), PlanContent.Slot("Loads", PlanContent.Pinned(0, 1, 0)));

            List<CheckJob> jobs = For(truck);

            Assert.Equal(new[] { "Truck[Crate]", "Truck[Barrel]", "Truck[Crate]" }, jobs.Select(Print));
            Assert.Equal(new[] { false, false, true }, jobs.Select(job => job.Steepest));
            Assert.Null(jobs[2].Candidate);
        }

        [Fact]
        public void AJobIsTheSameWhateverElseIsChecked()
        {
            StructureDef car = _content.Structure("Car");
            CheckJob alone = For(car).Single();
            _content.Structure("Boat");
            CheckJob again = For(car).Single();

            Assert.Equal(alone.FirstPlace, again.FirstPlace);
            Assert.Equal(alone.Rolled.PlanSeed, again.Rolled.PlanSeed);

            // By the hash of "T/Car|-1|": accepted lines rest on the place staying the same.
            Assert.Equal(FirstPlaceOfCar, alone.FirstPlace);
        }

        private const int FirstPlaceOfCar = 32;

        [Fact]
        public void FirstPlacesDiffer()
        {
            var places = new HashSet<int>();
            for (int i = 0; i < 40; i++)
                places.Add(For(_content.Structure("Piece " + i)).Single().FirstPlace);

            Assert.All(places, place => Assert.InRange(place, 0, CheckPlaces.Count - 1));
            Assert.Contains(places, place => place >= CheckPlaces.Count * 3 / 4);
            Assert.True(places.Count > 30, places.Count + " different places for 40 structures");
        }

        [Fact]
        public void ThePlanKeepsToTheRadiusOfWhatIsInTheSlot()
        {
            _content.Structure("Car");
            StructureDef shed = _content.Structure("Shed", null, PlanContent.Slot("Car", PlanContent.Pinned(500, 0, 0, true), chance: 0));

            CheckJob job = For(shed).Single();
            var planning = new PlanJob(job.Rolled, new FlatTerrain(), new Vector3D(10, 20, 30));

            Assert.Equal(PlanState.Planned, planning.Step(int.MaxValue));
            Assert.Equal(new[] { "Shed", "Car" }, planning.Plan.Pieces.Select(piece => piece.Structure.Id));
            Assert.Empty(planning.Plan.Dropped);
            Assert.InRange(planning.Plan.Radius, 500, job.Rolled.RadiusBound);
        }
    }
}
