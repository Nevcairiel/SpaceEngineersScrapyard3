using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // What players do to a cluster's grid with the clipboard and with merge blocks: a pasted
    // copy of it, a grid merged into it, and it merged into another grid.
    public sealed partial class TrackingTest
    {
        // A pasted copy is a new grid like any other: not tracked, and neither a player's
        // claim on it nor its close changes the cluster.
        private IEnumerable<string> PastedCopyPart()
        {
            int from = _log.Count;
            SpawnJob job = null;
            foreach (string step in LoneTruck(spawned => job = spawned))
                yield return step;

            ClusterRecord record = _table.Cluster(job.Cluster);
            IMyCubeGrid truck = GridOf(record);
            long player = Player();
            int ended = _table.Ended.Count;

            // As the clipboard has it: the saved form of the grid, with new entity ids.
            var data = (MyObjectBuilder_CubeGrid)truck.GetObjectBuilder(true);
            MatrixD pose = truck.WorldMatrix;
            data.PositionAndOrientation = new MyPositionAndOrientation(pose.Translation + _frame.Up * 30, pose.Forward, pose.Up);
            MyAPIGateway.Entities.RemapObjectBuilder(data);
            var copy = (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(data);
            if (copy == null || copy.EntityId == truck.EntityId)
            {
                yield return "the truck could not be pasted";
                yield break;
            }

            yield return null;
            yield return null;
            yield return CopyLeaves(record, copy, ended, "pasted");

            copy.ChangeGridOwnership(player, MyOwnershipShareModeEnum.Faction);
            for (int i = 0; i < 5; i++)
                yield return null;
            if (!copy.SmallOwners.Contains(player))
                yield return "the pasted truck did not take the player as its owner";
            yield return CopyLeaves(record, copy, ended, "claimed");

            copy.Close();
            yield return null;
            yield return null;
            yield return CopyLeaves(record, copy, ended, "closed");

            // The other way round, so that the two are really told apart.
            truck.Close();
            yield return null;
            if (_table.Cluster(record.Id) != null || _table.Ended.Count != ended + 1)
                yield return "after the truck itself was closed its cluster is " + (_table.Cluster(record.Id) != null ? "still live" : "gone without one ended entry");
            yield return Errors(from, "a pasted copy");
        }

        private string CopyLeaves(ClusterRecord record, IMyCubeGrid copy, int ended, string when)
        {
            TrackedGrid found;
            if (_table.Find(copy.EntityId, out found) != null)
                return "the copy of the truck is tracked once it was " + when;
            if (_table.Cluster(record.Id) != record || record.Grids.Count != 1 || !_table.Counts(record) || record.Grids[0].Claimed || _table.Ended.Count != ended)
                return "the copy of the truck that was " + when + " changed the cluster";
            return null;
        }

        // Grids merged into the cluster's: it keeps its entry. A block without an owner
        // changes nothing; with a player's block the grid is claimed, and the cluster ends.
        private IEnumerable<string> MergedIntoPart()
        {
            int from = _log.Count;
            SpawnJob job = null;
            foreach (string step in LoneTruck(spawned => job = spawned))
                yield return step;

            ClusterRecord record = _table.Cluster(job.Cluster);
            IMyCubeGrid truck = GridOf(record);
            long player = Player();
            int ended = _table.Ended.Count;
            TrackedGrid found;

            foreach (long owner in new[] { 0, player })
            {
                Vector3I cell = FreeCell(truck);
                IMyCubeGrid foreign = Foreign(truck, cell, owner, false);
                long foreignId = foreign.EntityId;
                int blocks = BlocksOf(truck);
                IMyCubeGrid survivor = truck.MergeGrid_MergeBlock(foreign, cell);
                if (survivor != truck || truck.GetCubeBlock(cell) == null || BlocksOf(truck) != blocks + 1)
                {
                    yield return "the foreign grid was not merged into the truck: the game gave " + (survivor == null ? "none" : survivor == truck ? "the truck" : "another grid") + " as the survivor";
                    yield break;
                }

                yield return null;
                yield return null;
                yield return null;
                if (_table.Find(foreignId, out found) != null || MyAPIGateway.Entities.GetEntityById(foreignId) != null)
                    yield return "the grid merged into the truck is " + (_table.Find(foreignId, out found) != null ? "tracked" : "still in the world");
                if (owner == 0)
                {
                    if (_table.Find(truck.EntityId, out found) != record || _table.Cluster(record.Id) != record || record.Grids.Count != 1 || !_table.Counts(record) || _table.Ended.Count != ended)
                        yield return "a grid without an owner merged into the truck changed its cluster";
                }
                else
                {
                    if (!truck.SmallOwners.Contains(player))
                        yield return "the truck has no block of the player after the player's grid was merged into it";
                    if (_table.Cluster(record.Id) != null || _table.Ended.Count != ended + 1)
                        yield return "after a player's grid was merged into the truck, its cluster is " + (_table.Cluster(record.Id) != null ? "still live" : "gone without one ended entry");
                }
            }

            yield return Errors(from, "grids merged into the cluster's");
        }

        // The cluster's grid merged into a static one: the game closes it, so its cluster
        // ends, and the grid that has its blocks now is not tracked.
        private IEnumerable<string> MergedAwayPart()
        {
            int from = _log.Count;
            SpawnJob job = null;
            foreach (string step in LoneTruck(spawned => job = spawned))
                yield return step;

            ClusterRecord record = _table.Cluster(job.Cluster);
            IMyCubeGrid truck = GridOf(record);
            long truckId = truck.EntityId;
            int ended = _table.Ended.Count;
            int blocks = BlocksOf(truck);

            Vector3I cell = FreeCell(truck);
            IMyCubeGrid foreign = Foreign(truck, cell, 0, true);
            IMyCubeGrid survivor = foreign.MergeGrid_MergeBlock(truck, -cell);
            if (survivor != foreign || BlocksOf(foreign) != blocks + 1)
            {
                yield return "the truck was not merged into the static grid: the game gave " + (survivor == null ? "none" : survivor == truck ? "the truck" : "another grid") + " as the survivor";
                yield break;
            }

            yield return null;
            yield return null;
            yield return null;
            TrackedGrid found;
            if (MyAPIGateway.Entities.GetEntityById(truckId) != null)
                yield return "the truck is still in the world after it was merged into another grid";
            if (_table.Find(truckId, out found) != null || _table.Find(foreign.EntityId, out found) != null)
                yield return (_table.Find(truckId, out found) != null ? "the truck" : "the grid it was merged into") + " is tracked after the merge";
            if (_table.Cluster(record.Id) != null || _table.Ended.Count != ended + 1)
                yield return "after the truck was merged into another grid, its cluster is " + (_table.Cluster(record.Id) != null ? "still live" : "gone without one ended entry");
            yield return Errors(from, "the cluster's grid merged into another");
        }

        // A truck as a cluster of its own, in the world with its job done.
        private IEnumerable<string> LoneTruck(Action<SpawnJob> spawned)
        {
            bool done = false;
            SpawnJob job = SpawnTruck(() => done = true);
            spawned(job);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > MostTicksPerSpawn)
                {
                    yield return "the truck's job has not ended after " + MostTicksPerSpawn + " ticks";
                    yield break;
                }

                yield return null;
            }

            // The tracker has asked its owners by then.
            yield return null;
            yield return null;
            ClusterRecord record = _table.Cluster(job.Cluster);
            if (job.State != SpawnState.Done || record == null || record.Grids.Count != 1 || GridOf(record) == null)
                yield return "the truck's job is " + job.State + " and its record " + (record == null ? "is not there" : "has " + record.Grids.Count + " grids");
        }

        private static IMyCubeGrid GridOf(ClusterRecord record)
        {
            return MyAPIGateway.Entities.GetEntityById(record.Grids[0].EntityId) as IMyCubeGrid;
        }

        private static int BlocksOf(IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            return blocks.Count;
        }

        // An identity of the test world that is a player's to the tracker.
        private static long Player()
        {
            var identities = new List<IMyIdentity>();
            MyAPIGateway.Players.GetAllIdentites(identities);
            IMyIdentity player = identities.Find(identity => MyAPIGateway.Players.TryGetSteamId(identity.IdentityId) != 0);
            if (player == null)
                throw new InvalidOperationException("the test world has no identity with a Steam id");
            return player.IdentityId;
        }

        // A cell of the grid that is free, on top of a full armour block.
        private static Vector3I FreeCell(IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks, block => block.BlockDefinition.Id.SubtypeName == "SmallBlockArmorBlock");
            foreach (IMySlimBlock block in blocks)
            {
                foreach (Vector3I way in Base6Directions.IntDirections)
                {
                    Vector3I cell = block.Min + way;
                    if (grid.GetCubeBlock(cell) == null && !grid.CubeExists(cell))
                        return cell;
                }
            }

            throw new InvalidOperationException("the truck has no free cell beside an armour block");
        }

        // A small container alone as a grid of its own, where that cell of the other grid is.
        private static IMyCubeGrid Foreign(IMyCubeGrid beside, Vector3I cell, long owner, bool isStatic)
        {
            MatrixD pose = beside.WorldMatrix;
            var data = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Small,
                DisplayName = "Scrapyard Test Foreign",
                IsStatic = isStatic,
                CreatePhysics = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows,
                PositionAndOrientation = new MyPositionAndOrientation(beside.GridIntegerToWorld(cell), pose.Forward, pose.Up),
            };
            data.CubeBlocks.Add(new MyObjectBuilder_CargoContainer
            {
                SubtypeName = "SmallBlockSmallContainer",
                Owner = owner,
                BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up),
            });
            MyAPIGateway.Entities.RemapObjectBuilder(data);
            var grid = (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(data);
            if (grid == null || BlocksOf(grid) != 1)
                throw new InvalidOperationException("the foreign grid could not be made");
            return grid;
        }
    }
}
