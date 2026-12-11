using System;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Xunit;

namespace Scrapyard.UnitTests.Spawning
{
    public class SpawnJobTests
    {
        private const PieceOutcome Waiting = PieceOutcome.Waiting, Started = PieceOutcome.Started, Added = PieceOutcome.Added,
            Failed = PieceOutcome.Failed, Skipped = PieceOutcome.Skipped;

        private readonly FakePieceFactory _factory = new FakePieceFactory();
        private readonly ClusterPlan _plan = new ClusterPlan();
        private SpawnJob _job;

        /// <summary>
        /// Adds a piece to the plan. Without a parent it hangs on the anchor, as every piece of
        /// a real plan does at the least. Several pieces of one structure get the same answer from the factory.
        /// </summary>
        private void Piece(string id, int blocks = 10, int parent = 0)
        {
            _plan.Pieces.Add(new PlannedPiece
            {
                Structure = new StructureDef { Mod = "A", Id = id, Piece = new PieceMeasure { Blocks = blocks } },
                Parent = _plan.Pieces.Count == 0 ? -1 : parent,
            });
        }

        private SpawnState Step(int budget = 1000)
        {
            if (_job == null)
                _job = new SpawnJob(_plan, 77, _factory, 7);
            _factory.Step++;
            return _job.Step(budget);
        }

        private SpawnState StepsUntilEnded()
        {
            for (int i = 0; i < 100; i++)
            {
                if (Step() != SpawnState.Running)
                    break;
            }

            return _job.State;
        }

        private void Steps(int count, int budget = 1000)
        {
            for (int i = 0; i < count; i++)
                Step(budget);
        }

        [Fact]
        public void TheAnchorIsStartedAloneAndFirst()
        {
            Piece("Hangar");
            Piece("Shed");
            Piece("Fence");

            Assert.Equal(SpawnState.Running, Step());

            Assert.Equal(new[] { "Hangar@1" }, _factory.Started);
            Assert.Equal(new[] { Started, Waiting, Waiting }, _job.Outcomes);
            Assert.Equal(10, _job.StartedBlocks);
            Assert.Equal(new[] { 77L }, _factory.Owners);
        }

        [Fact]
        public void EveryPieceIsStartedWithTheJobsClusterAndItsIndexInThePlan()
        {
            _factory.After("Truck", 3);
            Piece("Hangar");
            Piece("Truck");
            Piece("Wheelbarrow", parent: 1);
            Piece("Fence");

            Assert.Equal(SpawnState.Done, StepsUntilEnded());

            Assert.Equal(7, _job.Cluster);
            Assert.Equal(new[] { "Hangar@1", "Truck@2", "Fence@2", "Wheelbarrow@5" }, _factory.Started);
            Assert.Equal(new[] { 7L, 7L, 7L, 7L }, _factory.Tags.Select(tag => tag.Cluster));
            Assert.Equal(new[] { 0, 1, 3, 2 }, _factory.Tags.Select(tag => tag.Piece));
        }

        [Fact]
        public void NothingElseIsStartedWhileTheAnchorIsNotIn()
        {
            _factory.After("Hangar", 5);
            Piece("Hangar");
            Piece("Shed");

            Steps(5);

            Assert.Equal(new[] { "Hangar@1" }, _factory.Started);
            Assert.Equal(new[] { Started, Waiting }, _job.Outcomes);
            Assert.Equal(0, _job.StartedBlocks);
        }

        [Fact]
        public void PiecesAreStartedInThePlansOrderOnceTheAnchorIsIn()
        {
            Piece("Hangar");
            Piece("Shed");
            Piece("Fence");
            Piece("Truck");

            Steps(2);

            Assert.Equal(new[] { "Hangar@1", "Shed@2", "Fence@2", "Truck@2" }, _factory.Started);
            Assert.Equal(new[] { Added, Started, Started, Started }, _job.Outcomes);
            Assert.Equal(30, _job.StartedBlocks);
            Assert.Equal(SpawnState.Done, Step());
            Assert.Equal(new[] { Added, Added, Added, Added }, _job.Outcomes);
            Assert.Empty(_job.Failures);
        }

        [Fact]
        public void APinnedPieceIsStartedOnlyWhenItsParentIsIn()
        {
            _factory.After("Truck", 3);
            Piece("Hangar");
            Piece("Truck");
            Piece("Wheelbarrow", parent: 1);

            Steps(4);
            Assert.Equal(new[] { "Hangar@1", "Truck@2" }, _factory.Started);
            Assert.Equal(new[] { Added, Started, Waiting }, _job.Outcomes);

            Assert.Equal(SpawnState.Running, Step());
            Assert.Equal(new[] { "Hangar@1", "Truck@2", "Wheelbarrow@5" }, _factory.Started);
            Assert.Equal(SpawnState.Done, Step());
        }

        [Fact]
        public void APieceBehindAWaitingChildIsNotHeldUp()
        {
            _factory.After("Truck", 3);
            Piece("Hangar");
            Piece("Truck");
            Piece("Wheelbarrow", parent: 1);
            Piece("Fence");

            Steps(2);

            Assert.Equal(new[] { "Hangar@1", "Truck@2", "Fence@2" }, _factory.Started);
            Assert.Equal(new[] { Added, Started, Waiting, Started }, _job.Outcomes);
        }

        [Fact]
        public void TheBudgetLimitsWhatAStepStarts()
        {
            Piece("Hangar");
            Piece("One", 400);
            Piece("Two", 400);
            Piece("Three", 400);

            Steps(3, budget: 500);

            Assert.Equal(new[] { "Hangar@1", "One@2", "Two@2", "Three@3" }, _factory.Started);
            Assert.Equal(400, _job.StartedBlocks);
        }

        [Fact]
        public void OnePieceOverTheBudgetIsStartedAlone()
        {
            Piece("Hangar");
            Piece("Bridge", 2000);
            Piece("Fence");

            Steps(2, budget: 500);
            Assert.Equal(new[] { "Hangar@1", "Bridge@2" }, _factory.Started);
            Assert.Equal(2000, _job.StartedBlocks);

            Step(500);
            Assert.Equal(new[] { "Hangar@1", "Bridge@2", "Fence@3" }, _factory.Started);
        }

        [Fact]
        public void WithNoBudgetLeftAStepStartsNothingButStillLooksAtItsPieces()
        {
            Piece("Hangar");
            Piece("Shed");

            Step(0);
            Assert.Empty(_factory.Started);

            Step();
            Step(0);
            Assert.Equal(new[] { "Hangar@2" }, _factory.Started);
            Assert.Equal(new[] { Added, Waiting }, _job.Outcomes);
        }

        [Fact]
        public void AFailedPieceIsLeftOutAndTheJobGoesOn()
        {
            _factory.Fails("Shed", "the game created 1 of its 2 grids");
            Piece("Hangar");
            Piece("Shed");
            Piece("Fence");

            Steps(2);
            Assert.Equal(SpawnState.Done, Step());

            Assert.Equal(new[] { Added, Failed, Added }, _job.Outcomes);
            Assert.Equal(new[] { "A/Shed: the game created 1 of its 2 grids" }, _job.Failures);
            Assert.Empty(_factory.Discarded);
        }

        [Fact]
        public void FailuresAreInThePlansOrder()
        {
            _factory.After("Shed", 3);
            _factory.Fails("Shed", "late");
            _factory.Fails("Fence", "early");
            Piece("Hangar");
            Piece("Shed");
            Piece("Fence");

            Steps(3);
            Assert.Equal(new[] { "A/Fence: early" }, _job.Failures);

            Steps(2);
            Assert.Equal(new[] { "A/Shed: late", "A/Fence: early" }, _job.Failures);
            Assert.Equal(SpawnState.Done, _job.State);
        }

        [Fact]
        public void WhatIsPinnedOnAFailedPieceIsSkippedAndNeverStarted()
        {
            _factory.Fails("Truck", "no");
            Piece("Hangar");
            Piece("Truck");
            Piece("Wheelbarrow", parent: 1);
            Piece("Shovel", parent: 2);
            Piece("Fence");

            Steps(2);
            Assert.Equal(SpawnState.Running, _job.State);
            Assert.Equal(SpawnState.Done, Step());

            Assert.Equal(new[] { Added, Failed, Skipped, Skipped, Added }, _job.Outcomes);
            Assert.Equal(new[] { "Hangar@1", "Truck@2", "Fence@2" }, _factory.Started);
            Assert.Equal(new[] { "A/Truck: no" }, _job.Failures);
        }

        [Fact]
        public void AFailedAnchorFailsTheJobAndNothingElseWasStarted()
        {
            _factory.Fails("Hangar", "the prefab 'Hangar' can't be read");
            Piece("Hangar");
            Piece("Shed");
            Piece("Wheelbarrow", parent: 1);

            Assert.Equal(SpawnState.Running, Step());
            Assert.Equal(SpawnState.Failed, Step());

            Assert.Equal(new[] { Failed, Skipped, Skipped }, _job.Outcomes);
            Assert.Equal(new[] { "Hangar@1" }, _factory.Started);
            Assert.Equal(new[] { "A/Hangar: the prefab 'Hangar' can't be read" }, _job.Failures);

            Assert.Equal(SpawnState.Failed, Step());
            Assert.Equal(new[] { "Hangar@1" }, _factory.Started);
        }

        [Fact]
        public void APieceThatNeverAnswersIsDiscardedAndFailsAfterTheTimeout()
        {
            _factory.NeverAnswers("Shed");
            Piece("Hangar");
            Piece("Shed");
            Piece("Fence");

            // The shed is started in step 2 and seen working in the 600 steps after it.
            Steps(2 + SpawnSettings.PieceTimeoutTicks);
            Assert.Equal(SpawnState.Running, _job.State);
            Assert.Equal(new[] { Added, Started, Added }, _job.Outcomes);
            Assert.Empty(_factory.Discarded);

            Assert.Equal(SpawnState.Done, Step());
            Assert.Equal(new[] { Added, Failed, Added }, _job.Outcomes);
            Assert.Equal(new[] { "Shed@" + (3 + SpawnSettings.PieceTimeoutTicks) }, _factory.Discarded);
            Assert.Equal(new[] { "A/Shed: it was not created in time" }, _job.Failures);
        }

        [Fact]
        public void EachPieceHasItsOwnTimeout()
        {
            _factory.NeverAnswers("Truck");
            _factory.NeverAnswers("Wheelbarrow");
            Piece("Hangar");
            Piece("Truck", 600);
            Piece("Wheelbarrow", 600);

            // A budget of 500 starts the truck in step 2 and the wheelbarrow in step 3.
            Steps(4 + SpawnSettings.PieceTimeoutTicks, budget: 500);

            Assert.Equal(new[] { "Hangar@1", "Truck@2", "Wheelbarrow@3" }, _factory.Started);
            Assert.Equal(new[] { "Truck@" + (3 + SpawnSettings.PieceTimeoutTicks), "Wheelbarrow@" + (4 + SpawnSettings.PieceTimeoutTicks) }, _factory.Discarded);
            Assert.Equal(SpawnState.Done, _job.State);
        }

        [Fact]
        public void APieceWithoutAParentStillWaitsForTheAnchorAndFallsWithIt()
        {
            _factory.After("Hangar", 3);
            _factory.Fails("Hangar", "no");
            Piece("Hangar");
            Piece("Shed");
            _plan.Pieces[1].Parent = -1;

            Steps(3);
            Assert.Equal(new[] { "Hangar@1" }, _factory.Started);
            Assert.Equal(new[] { Started, Waiting }, _job.Outcomes);

            Assert.Equal(SpawnState.Failed, Step());
            Assert.Equal(new[] { Failed, Skipped }, _job.Outcomes);
        }

        [Fact]
        public void APieceWithoutAParentIsStartedOnceTheAnchorIsIn()
        {
            Piece("Hangar");
            Piece("Shed");
            _plan.Pieces[1].Parent = -1;

            Steps(2);

            Assert.Equal(new[] { "Hangar@1", "Shed@2" }, _factory.Started);
        }

        [Fact]
        public void AFailureWithoutWordsIsStillListed()
        {
            _factory.FailsWithoutWords("Shed");
            Piece("Hangar");
            Piece("Shed");

            Steps(3);

            Assert.Equal(new[] { Added, Failed }, _job.Outcomes);
            Assert.Equal(new[] { "A/Shed: it failed" }, _job.Failures);
        }

        [Fact]
        public void AnAnchorThatNeverAnswersFailsTheJob()
        {
            _factory.NeverAnswers("Hangar");
            Piece("Hangar");
            Piece("Shed");

            Steps(1 + SpawnSettings.PieceTimeoutTicks);
            Assert.Equal(SpawnState.Running, _job.State);

            Assert.Equal(SpawnState.Failed, Step());
            Assert.Equal(new[] { Failed, Skipped }, _job.Outcomes);
            Assert.Single(_factory.Discarded);
        }

        [Fact]
        public void CancelDiscardsWhatIsWorkingAndStartsNothingMore()
        {
            _factory.After("Truck", 5);
            _factory.After("Fence", 5);
            Piece("Hangar");
            Piece("Truck");
            Piece("Wheelbarrow", parent: 1);
            Piece("Fence", 990);
            Piece("Shed");

            // The fence fills the budget, so the shed waits though its parent stands.
            Steps(2);
            Assert.Equal(1000, _job.StartedBlocks);
            _job.Cancel();

            Assert.Equal(SpawnState.Failed, _job.State);
            Assert.Equal(new[] { "Truck@2", "Fence@2" }, _factory.Discarded);
            Assert.Equal(new[] { Added, Failed, Skipped, Failed, Skipped }, _job.Outcomes);
            Assert.Equal(new[] { "A/Truck: the job was cancelled", "A/Fence: the job was cancelled" }, _job.Failures);

            Steps(10);
            Assert.Equal(0, _job.StartedBlocks);
            _job.Cancel();
            Assert.Equal(3, _factory.Started.Count);
            Assert.Equal(2, _factory.Discarded.Count);
            Assert.Equal(SpawnState.Failed, _job.State);
        }

        [Fact]
        public void CancelBeforeTheFirstStepSkipsEverything()
        {
            Piece("Hangar");
            Piece("Shed");
            _job = new SpawnJob(_plan, 77, _factory, 7);

            _job.Cancel();

            Assert.Equal(SpawnState.Failed, _job.State);
            Assert.Equal(new[] { Skipped, Skipped }, _job.Outcomes);
            Assert.Empty(_job.Failures);
            Assert.Equal(SpawnState.Failed, Step());
            Assert.Empty(_factory.Started);
        }

        [Fact]
        public void CancelKeepsTheWordsOfAPieceThatHasFailedMeanwhile()
        {
            _factory.Fails("Shed", "no");
            _factory.After("Shed", 0);
            Piece("Hangar");
            Piece("Shed");

            Steps(2);
            _job.Cancel();

            Assert.Equal(new[] { "A/Shed: no" }, _job.Failures);
        }

        [Fact]
        public void CancelWithAReasonGivesItToTheDiscardedPiecesAndOnceToTheJob()
        {
            _factory.After("Truck", 5);
            Piece("Hangar");
            Piece("Truck");
            Piece("Wheelbarrow", parent: 1);

            Steps(2);
            _job.Cancel("a step failed unexpectedly: InvalidOperationException: no");

            Assert.Equal(SpawnState.Failed, _job.State);
            Assert.Equal(new[] { "Truck@2" }, _factory.Discarded);
            Assert.Equal(new[] { Added, Failed, Skipped }, _job.Outcomes);
            Assert.Equal(new[] { "A/Truck: a step failed unexpectedly: InvalidOperationException: no", "a step failed unexpectedly: InvalidOperationException: no" }, _job.Failures);
        }

        [Fact]
        public void CancelGoesOnPastAPieceWhoseDiscardThrows()
        {
            _factory.After("Truck", 5);
            _factory.After("Fence", 5);
            _factory.DiscardThrows("Truck");
            _factory.DiscardThrows("Fence");
            Piece("Hangar");
            Piece("Truck");
            Piece("Wheelbarrow", parent: 1);
            Piece("Fence");

            Steps(2);
            InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => _job.Cancel("why"));

            // The first exception leaves once the job is cancelled as a whole; each piece
            // whose discard threw says so.
            Assert.Equal("discarding Truck throws", thrown.Message);
            Assert.Equal(SpawnState.Failed, _job.State);
            Assert.Equal(new[] { "Truck@2", "Fence@2" }, _factory.Discarded);
            Assert.Equal(new[] { Added, Failed, Skipped, Failed }, _job.Outcomes);
            Assert.Equal(new[]
            {
                "A/Truck: why; discarding it failed unexpectedly: InvalidOperationException: discarding Truck throws",
                "A/Fence: why; discarding it failed unexpectedly: InvalidOperationException: discarding Fence throws",
                "why",
            }, _job.Failures);

            Steps(10);
            Assert.Equal(3, _factory.Started.Count);
        }

        [Fact]
        public void CancelWithAReasonAndNothingStartedHasOnlyTheJobsLine()
        {
            Piece("Hangar");
            Piece("Shed");

            // With no budget in the second step the anchor is seen and the shed not started.
            Step();
            Step(0);
            _job.Cancel("why");

            Assert.Empty(_factory.Discarded);
            Assert.Equal(new[] { Added, Skipped }, _job.Outcomes);
            Assert.Equal(new[] { "why" }, _job.Failures);
        }

        [Fact]
        public void CancelWithAReasonKeepsTheWordsOfAPieceThatHasFailedMeanwhile()
        {
            _factory.Fails("Shed", "no");
            _factory.After("Shed", 0);
            Piece("Hangar");
            Piece("Shed");

            Steps(2);
            _job.Cancel("why");

            Assert.Equal(new[] { "A/Shed: no", "why" }, _job.Failures);
        }

        [Fact]
        public void ASecondCancelChangesNothing()
        {
            _factory.After("Truck", 5);
            Piece("Hangar");
            Piece("Truck");
            Steps(2);

            _job.Cancel("why");
            _job.Cancel("again");
            _job.Cancel();

            Assert.Equal(new[] { "A/Truck: why", "why" }, _job.Failures);
            Assert.Single(_factory.Discarded);
            Assert.Equal(new[] { Added, Failed }, _job.Outcomes);
        }

        [Fact]
        public void CancelWithAReasonLeavesAFinishedJobAsItIs()
        {
            Piece("Hangar");
            Steps(2);

            _job.Cancel("why");

            Assert.Equal(SpawnState.Done, _job.State);
            Assert.Empty(_job.Failures);
        }

        [Fact]
        public void APlanWithoutPiecesIsDone()
        {
            Assert.Equal(SpawnState.Done, Step());
            Assert.Empty(_job.Outcomes);
        }

        [Fact]
        public void CancelLeavesAFinishedJobAsItIs()
        {
            Piece("Hangar");
            Steps(2);

            _job.Cancel();

            Assert.Equal(SpawnState.Done, _job.State);
            Assert.Equal(new[] { Added }, _job.Outcomes);
            Assert.Empty(_factory.Discarded);
        }

        [Fact]
        public void AJobWithOnePieceIsDoneInTheStepItIsIn()
        {
            Piece("Hangar");

            Assert.Equal(SpawnState.Running, Step());
            Assert.Equal(SpawnState.Done, Step());
            Assert.Equal(new[] { Added }, _job.Outcomes.ToArray());
        }
    }
}
