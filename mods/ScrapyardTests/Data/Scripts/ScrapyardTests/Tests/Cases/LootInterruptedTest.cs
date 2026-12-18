using System;
using System.Collections.Generic;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Loot;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using Scrapyard.Game.Tracking;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Loot that is interrupted, with a table, tracker, runner and queue of the case's own and
    /// a budget of one unit a tick, in three parts: the container of a structure whose
    /// processing splits it lies on the part that came off; the second of two hangars in one
    /// cluster is closed before the queue begins; a player takes the first hangar after its
    /// roll, before the tracker has heard of it. The queue's lines go to the case. Every grid
    /// of a part is gone before the next part begins, and every grid of the case at its end.
    /// </summary>
    public sealed class LootInterruptedTest : IGameTest, IAbandonableGameTest
    {
        private const string Mod = "ScrapyardTests";
        private const string SmallContainer = "CargoContainer/LargeBlockSmallContainer";

        // How long the case waits for the queue to be through with a cluster, for a part's
        // grids to be gone, and at its end for its grids to be gone once more.
        private const int MostTicksForLoot = 120;
        private const int MostTicksToClose = 60;
        private const int MostTicksToLeave = 120;

        private readonly HashSet<long> _before = new HashSet<long>();

        // The grids before the case were all taken: only then are the others the case's to close.
        private bool _counted;
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private long _founder;
        private long _player;
        private int _tick;

        private ContentRegistry _content;
        private ClusterTable _table;
        private ClusterTracker _tracker;
        private SpawnRunner _runner;
        private LootQueue _queue;
        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();

        // The queue's and the world's lines, and the tick of each, from the part's T.
        private readonly List<string> _lines = new List<string>();
        private readonly List<long> _lineAt = new List<long>();

        // The summary lines the parts expected, in order: at the end the whole log must be these.
        private readonly List<string> _expectedLines = new List<string>();

        // When the case's world asked whether the identity the block is given to is a
        // player's: the table's tick of each question, and whether it came within the queue's
        // update. The tracker asks through a delegate of its own.
        private readonly List<long> _askedAt = new List<long>();
        private readonly List<bool> _askedInQueue = new List<bool>();
        private bool _inQueue;

        private StructureDef _split;
        private StructureDef _hangar;

        // The part's cluster, the table's tick when its job ended and the queue took it (T),
        // and where its lines begin.
        private long _cluster;
        private long _addedAt = -1;
        private int _firstLine;

        // The inventories the part watches after each update of the queue.
        private readonly List<Watched> _watched = new List<Watched>();

        // Set once the case's steps have ended: why it failed, or null; and when it began to leave.
        private bool _leaving;
        private string _failure;
        private int _leftAt;
        private string _sweepFailure;

        public string Name
        {
            get { return "loot-interrupted"; }
        }

        // Three spawns, each with its loot and its close, and the end.
        public int TimeoutTicks
        {
            get { return 3 * (LootCase.MostTicksToSpawn + MostTicksForLoot + MostTicksToClose + 20) + MostTicksToLeave + 100; }
        }

        // Per tick: the tracker, the case's step, the runner, the queue, and then a look at
        // the watched inventories, so that each change is noted with the tick of the queue's
        // update that made it.
        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            if (!_leaving)
            {
                try
                {
                    if (_tracker != null)
                        _tracker.Update();
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    bool more = _run.MoveNext();
                    if (_runner != null)
                        _runner.Update();
                    if (_queue != null)
                    {
                        _inQueue = true;
                        try
                        {
                            _queue.Update();
                        }
                        finally
                        {
                            _inQueue = false;
                        }
                    }

                    Watch();
                    if (more && _run.Current == null)
                        return GameTestStatus.Running;
                    _failure = more ? _run.Current : null;
                }
                catch (Exception e)
                {
                    _failure = e.ToString();
                }

                // Cleared, never disposed: the game's rewriter miscounts an iterator disposed
                // while it waits at a yield.
                _run = null;
                _leaving = true;
                _leftAt = _tick;
                Close();
                return GameTestStatus.Running;
            }

            if (!Left())
                return GameTestStatus.Running;
            context.Message = _failure;
            return _failure == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        // The first stage of leaving, as a failure in the update begins it; once leaving,
        // it has run. The second stage waits ticks for the grids to go, which this one
        // call cannot.
        public void Abandon()
        {
            if (!_leaving)
                Close();
        }

        // Each step gives null to be called again in the next tick, or what is wrong.
        private IEnumerable<string> Run()
        {
            string wrong = Setup();
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            foreach (string step in SplitPart())
                yield return step;
            foreach (string step in Cleared("the split structure"))
                yield return step;
            foreach (string step in ClosedPart())
                yield return step;
            foreach (string step in Cleared("the hangars of which one was closed"))
                yield return step;
            foreach (string step in ClaimPart())
                yield return step;
            foreach (string step in Cleared("the hangars of which one was claimed"))
                yield return step;
        }

        private string Setup()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities);
            foreach (IMyEntity entity in entities)
            {
                if (entity is MyPlanet)
                    _planet = (MyPlanet)entity;
                if (entity is IMyCubeGrid)
                    _before.Add(entity.EntityId);
            }

            _counted = true;

            if (_planet == null)
                return "no planet in the test world";
            if (ScrapyardSession.Prefabs == null)
                return "the session has no prefab loader";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;

            var identities = new List<IMyIdentity>();
            MyAPIGateway.Players.GetAllIdentites(identities);
            IMyIdentity player = identities.Find(identity => LootCase.IsPlayer(identity.IdentityId));
            if (player == null)
                return "the test world has no identity with a Steam id";
            _player = player.IdentityId;

            // The case's rule sets in a registry of its own: one ice container for the split
            // structure's box, ice for both Freight blocks of the hangar.
            _content = new ContentRegistry(new ContentLog());
            var box = new LootRuleSet { Mod = Mod, Id = "LootInterruptedBox" };
            box.Rules.Add(new LootRule
            {
                Number = 1,
                Container = LootCase.IceType,
                Blocks = new List<BlockMatch> { new BlockMatch { Type = "CargoContainer", Subtype = "LargeBlockSmallContainer" } },
                Count = new IntRange(1, 1),
            });
            var freights = new LootRuleSet { Mod = Mod, Id = "LootInterruptedFreights" };
            freights.Rules.Add(new LootRule
            {
                Number = 1,
                Container = LootCase.IceType,
                Blocks = new List<BlockMatch>
                {
                    new BlockMatch { Type = "CubeBlock", Subtype = "Freight2" },
                    new BlockMatch { Type = "CubeBlock", Subtype = "Freight3" },
                },
                Fraction = 1,
            });
            _content.LootRuleSets.Add(box.Key, box);
            _content.LootRuleSets.Add(freights.Key, freights);

            string wrong;
            _split = SplitTest.Measured(out wrong);
            if (_split == null)
                return wrong;
            _split.Loot = box.Key;
            _hangar = LootCase.HangarStructure(out wrong);
            if (_hangar == null)
                return wrong;
            _hangar.Loot = freights.Key;

            _terrain = new PlanetTerrain(_planet);
            _table = new ClusterTable();
            _tracker = new ClusterTracker(_table, LootCase.IsPlayer);
            _queue = new LootQueue(_content, _table, new GameLootWorld(WorldIsPlayer, _lines.Add), new LootSettings { ContainersPerTick = 1 }, _lines.Add);
            _runner = new SpawnRunner(new PieceFactory(ScrapyardSession.Prefabs, new PlaceholderPool(), _tracker), _tracker, _queue);
            return null;
        }

        // The world's question whether an identity is a player's, as the session asks it; a
        // question about the identity the block is given to is noted.
        private bool WorldIsPlayer(long identity)
        {
            if (identity == _player)
            {
                _askedAt.Add(_table.Now);
                _askedInQueue.Add(_inQueue);
            }

            return LootCase.IsPlayer(identity);
        }

        // --- the parts ----------------------------------------------------------------------

        // The split structure: its box is on the part that came off at the spawn, empty, and
        // the queue fills it there.
        private IEnumerable<string> SplitPart()
        {
            var frame = new MapFrame(_terrain, _planet.WorldMatrix.Translation + Vector3D.Normalize(TestSites.Split) * _planet.AverageRadius);
            Standing standing = PieceStand.At(_terrain, frame, _split, Vector2D.Zero, 0, false);
            if (!standing.World.IsValid())
            {
                yield return "the ground at the split structure's site could not be read";
                yield break;
            }

            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(new PlannedPiece { Structure = _split, Kind = PieceKind.Anchor, World = standing.World, Footprint = standing.Footprint, Bottom = standing.Bottom });
            foreach (string step in Spawned(plan, "the split structure"))
                yield return step;

            // The part is in the record before the queue lists the piece at T+3.
            // Bounded by the case's own ticks too: the table's clock is under test.
            ClusterRecord record;
            TrackedGrid part;
            int start = _tick;
            while (true)
            {
                record = _table.Cluster(_cluster);
                part = record == null ? null : record.Grids.Find(grid => grid.Grid == -1);
                if (part != null || Since() >= 3)
                    break;
                if (_tick - start > MostTicksForLoot)
                {
                    yield return "the table's clock went from T to T+" + Since() + " in " + (_tick - start) + " ticks of the case, and the split structure's part is not in the record";
                    yield break;
                }

                yield return null;
            }

            TrackedGrid original = record == null ? null : record.Grids.Find(grid => grid.Grid == 0);
            if (record == null || record.Placing || original == null || part == null || original.Piece != 0 || part.Piece != 0 || record.Grids.Count != 2)
            {
                yield return "at T+" + Since() + " the split structure's record " + (record == null ? "is not live" : "is " + (record.Placing ? "being placed" : "placed") + " with " + Grids(record))
                    + "; expected it placed, with the original (grid 0) and the part (grid -1) of piece 0";
                yield break;
            }

            var partGrid = MyAPIGateway.Entities.GetEntityById(part.EntityId) as IMyCubeGrid;
            IMySlimBlock box = null;
            int boxes = 0;
            if (partGrid != null && !partGrid.MarkedForClose)
            {
                var blocks = new List<IMySlimBlock>();
                partGrid.GetBlocks(blocks, slim => slim.FatBlock != null && LootCase.TypeOf(slim) == SmallContainer);
                boxes = blocks.Count;
                if (boxes == 1)
                    box = blocks[0];
            }

            if (box == null)
            {
                yield return "the tracked part " + part.EntityId + " of the split structure " + (partGrid == null || partGrid.MarkedForClose ? "is not in the world" : "has " + boxes + " small containers, expected the box alone");
                yield break;
            }

            string before = LootCase.Contents(LootCase.Inventory(box));
            LootCase.Note(Name, "T+" + Since() + ": the box at " + box.Min + " on the part " + part.EntityId + " holds " + before + " before its fill");
            if (before != "[]")
            {
                yield return "the box on the part of the split structure holds " + before + " before its fill, expected nothing";
                yield break;
            }

            Watched watchedBox = Watch("the box", box);
            foreach (string step in LootDone())
                yield return step;

            MyInventory inventory = LootCase.Inventory(box);
            if (box.CubeGrid.EntityId != part.EntityId || !LootCase.IceAlone(inventory))
            {
                yield return "the box holds " + LootCase.Contents(inventory) + " on grid " + box.CubeGrid.EntityId + ", expected ice alone on the part " + part.EntityId;
                yield break;
            }

            string wrong = Ticks(watchedBox, 4) ?? Line("1 filled, 0 left, 0 datapads", 4);
            if (wrong != null)
                yield return wrong;
        }

        // Two hangars in one cluster; the second's grid is closed before the queue begins. The
        // first is filled, and the second counts nothing.
        private IEnumerable<string> ClosedPart()
        {
            ClusterPlan plan;
            string wrong = TwoHangars(out plan);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            foreach (string step in Spawned(plan, "the two hangars of which one is closed"))
                yield return step;

            ClusterRecord record = _table.Cluster(_cluster);
            IMySlimBlock freight2, freight3;
            wrong = Hangar(record, 0, out freight2, out freight3);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            List<TrackedGrid> second = record.Grids.FindAll(grid => grid.Piece == 1);
            if (second.Count == 0)
            {
                yield return "the record of the two hangars has no grid of piece 1: " + Grids(record);
                yield break;
            }

            Watched watched2 = Watch("piece 0's Freight2", freight2);
            Watched watched3 = Watch("piece 0's Freight3", freight3);
            long since = Since();
            if (since >= 3)
            {
                yield return "the case could close piece 1's grid only at T+" + since + ", after the queue began";
                yield break;
            }

            foreach (TrackedGrid grid in second)
            {
                IMyEntity entity = MyAPIGateway.Entities.GetEntityById(grid.EntityId);
                if (entity != null)
                    entity.Close();
            }

            LootCase.Note(Name, "T+" + since + ": piece 1's grid closed (" + Grids(record) + ")");
            yield return null;

            record = _table.Cluster(_cluster);
            if (record == null || record.Grids.Exists(grid => grid.Piece == 1) || !record.Grids.Exists(grid => grid.Piece == 0))
            {
                yield return "at T+" + Since() + ", after piece 1's grid was closed, the record " + (record == null ? "is gone" : "has " + Grids(record)) + "; expected piece 0's grid alone to keep it";
                yield break;
            }

            foreach (string step in LootDone())
                yield return step;

            MyInventory inventory2 = LootCase.Inventory(freight2), inventory3 = LootCase.Inventory(freight3);
            if (!LootCase.WithIce(inventory2, LootCase.Freight2Prefab) || !LootCase.WithIce(inventory3, LootCase.Freight3Prefab))
            {
                yield return "piece 0's Freight2 holds " + LootCase.Contents(inventory2) + " and Freight3 " + LootCase.Contents(inventory3) + ", expected in each what the prefab gave, and ice";
                yield break;
            }

            wrong = Ticks(watched2, 4) ?? Ticks(watched3, 5) ?? Line("2 filled, 0 left, 0 datapads", 6);
            if (wrong != null)
                yield return wrong;
        }

        // Two hangars in one cluster; a player takes the first after its roll and its first
        // block, in a tick the tracker has counted before, so that only the world's fresh look
        // at the owners stops the second block. The second hangar is filled.
        private IEnumerable<string> ClaimPart()
        {
            ClusterPlan plan;
            string wrong = TwoHangars(out plan);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            foreach (string step in Spawned(plan, "the two hangars of which one is claimed"))
                yield return step;

            ClusterRecord record = _table.Cluster(_cluster);
            IMySlimBlock freight2, freight3, second2, second3;
            wrong = Hangar(record, 0, out freight2, out freight3);
            string wrongSecond = Hangar(record, 1, out second2, out second3);
            wrong = wrong ?? wrongSecond;
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            Watched watched2 = Watch("piece 0's Freight2", freight2);
            Watched watched3 = Watch("piece 0's Freight3", freight3);
            Watched watchedSecond2 = Watch("piece 1's Freight2", second2);
            Watched watchedSecond3 = Watch("piece 1's Freight3", second3);

            // The block to give away, chosen as loot-world chooses it.
            IMyCubeGrid grid = freight3.CubeGrid;
            MyCubeBlock owned = null;
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            foreach (IMySlimBlock slim in blocks)
            {
                if (slim.FatBlock != null && slim.FatBlock.OwnerId == _founder && slim.FatBlock.IsFunctional)
                {
                    owned = (MyCubeBlock)slim.FatBlock;
                    break;
                }
            }

            if (owned == null)
            {
                yield return "the grid of piece 0's Freight3 has no functional block that the founder of SCRAP owns";
                yield break;
            }

            // Piece 0 is rolled and its Freight2 filled: Freight3 is next.
            int start = _tick;
            while (!(LootCase.WithIce(LootCase.Inventory(freight2), LootCase.Freight2Prefab) && _queue.IsPending(_cluster)))
            {
                if (watched3.ChangedAt >= 0)
                {
                    yield return "piece 0's Freight3 changed at T+" + watched3.ChangedAt + " before the case saw Freight2 filled";
                    yield break;
                }

                if (_tick - start > MostTicksForLoot)
                {
                    yield return "piece 0's Freight2 holds " + LootCase.Contents(LootCase.Inventory(freight2)) + " after " + MostTicksForLoot + " ticks, expected what the prefab gave and ice, with the cluster pending";
                    yield break;
                }

                yield return null;
            }

            string freight3Before = LootCase.Contents(LootCase.Inventory(freight3));
            if (freight3Before != LootCase.Freight3Prefab)
            {
                yield return "when piece 0's Freight2 is filled, its Freight3 holds " + freight3Before + ", expected what the prefab gives: " + LootCase.Freight3Prefab;
                yield break;
            }

            // In this tick the tracker has had its one update. The block is given away, the
            // table still knows nothing of it, and the runner's and the queue's updates follow
            // this step with no other in between.
            long gridId = grid.EntityId, block = freight3.FatBlock.EntityId;
            Vector3I min = freight3.Min;
            if (_askedAt.Count != 0)
            {
                yield return "before the block was given away the case's world had asked " + _askedAt.Count + " times whether the player's identity is a player's";
                yield break;
            }

            long claimedAt = Since();
            owned.ChangeOwner(_player, MyOwnershipShareModeEnum.None);
            TrackedGrid tracked;
            ClusterRecord found = _table.Find(gridId, out tracked);
            LootCase.Note(Name, "T+" + Since() + ": " + LootCase.TypeOf(owned.SlimBlock) + " at " + ((IMySlimBlock)owned.SlimBlock).Min + " of piece 0 given to the player; the table takes its grid as "
                + (tracked == null ? "not tracked" : tracked.Claimed ? "claimed" : "not claimed"));
            if (found == null || found.Id != _cluster || tracked.Claimed)
            {
                yield return "right after the block was given away the table takes the grid of piece 0 as " + (found == null || found.Id != _cluster ? "not the cluster's" : "claimed")
                    + ", so the table, not the world's look at the owners, would stop the queue";
                yield break;
            }

            yield return null;

            // The first thing in the next step, after the tracker's next update and before
            // anything of the case asks the world: during the queue's update of the claim's
            // tick the world asked about the player's identity, and at no other time; Freight3
            // is as it was, the same live block on the same grid; and the table has the claim.
            var asks = new List<string>();
            bool inUpdate = _askedAt.Count > 0;
            for (int i = 0; i < _askedAt.Count; i++)
            {
                asks.Add("T+" + (_askedAt[i] - _addedAt) + (_askedInQueue[i] ? " in the queue's update" : " outside the queue's update"));
                inUpdate &= _askedInQueue[i] && _askedAt[i] - _addedAt == claimedAt;
            }

            LootCase.Note(Name, "T+" + Since() + ": the case's world asked about the player's identity " + _askedAt.Count + " times: " + string.Join(", ", asks));
            if (!inUpdate)
            {
                yield return "the case's world asked about the player's identity " + _askedAt.Count + " times (" + string.Join(", ", asks) + "), expected only in the queue's update at T+" + claimedAt
                    + ": Freight3 being left does not show the world's look at the owners";
                yield break;
            }

            IMySlimBlock now = grid.MarkedForClose ? null : grid.GetCubeBlock(min);
            string freight3Now = LootCase.Contents(LootCase.Inventory(freight3));
            if (now == null || now.Min != min || now.FatBlock == null || now.FatBlock.MarkedForClose || now.FatBlock.EntityId != block || now.CubeGrid.EntityId != gridId)
            {
                yield return "at T+" + Since() + " piece 0's Freight3 is no longer block " + block + " at " + min + " on grid " + gridId + ", so its being left says nothing of the claim";
                yield break;
            }

            if (freight3Now != freight3Before || !LootCase.WithIce(LootCase.Inventory(freight2), LootCase.Freight2Prefab))
            {
                yield return "at T+" + Since() + " piece 0's Freight3 holds " + freight3Now + " and Freight2 " + LootCase.Contents(LootCase.Inventory(freight2)) + ", expected " + freight3Before + ", and what the prefab gave and ice";
                yield break;
            }

            found = _table.Find(gridId, out tracked);
            LootCase.Note(Name, "T+" + Since() + ": piece 0's Freight3 still holds " + freight3Now + "; the table takes its grid as " + (tracked == null ? "not tracked" : tracked.Claimed ? "claimed" : "not claimed"));
            if (found == null || found.Id != _cluster || !tracked.Claimed)
            {
                yield return "in the tick after the block was given away the tracker's table takes the grid of piece 0 as " + (found == null || found.Id != _cluster ? "not the cluster's" : "not claimed");
                yield break;
            }

            foreach (string step in LootDone())
                yield return step;

            MyInventory inventory2 = LootCase.Inventory(second2), inventory3 = LootCase.Inventory(second3);
            if (_table.Cluster(_cluster) == null || !LootCase.WithIce(inventory2, LootCase.Freight2Prefab) || !LootCase.WithIce(inventory3, LootCase.Freight3Prefab))
            {
                yield return "after the claim the cluster is " + (_table.Cluster(_cluster) == null ? "gone" : "live") + ", piece 1's Freight2 holds " + LootCase.Contents(inventory2)
                    + " and Freight3 " + LootCase.Contents(inventory3) + "; expected it live and in each what the prefab gave, and ice";
                yield break;
            }

            freight3Now = LootCase.Contents(LootCase.Inventory(freight3));
            if (watched3.ChangedAt >= 0 || freight3Now != freight3Before)
            {
                yield return "piece 0's Freight3 on the claimed grid holds " + freight3Now + (watched3.ChangedAt >= 0 ? ", changed at T+" + watched3.ChangedAt : "") + ", expected " + freight3Before;
                yield break;
            }

            wrong = Ticks(watched2, 4) ?? Ticks(watchedSecond2, 7) ?? Ticks(watchedSecond3, 8) ?? Line("3 filled, 1 left, 0 datapads", 8);
            if (wrong != null)
                yield return wrong;
        }

        // --- the steps the parts share ------------------------------------------------------

        // The plan of the case's hangar at the first loot site as the anchor and at the second
        // as a piece scattered by it, each with the matrix its own site gave it.
        private string TwoHangars(out ClusterPlan plan)
        {
            plan = null;
            MapFrame first, second;
            PlannedPiece anchor, scattered;
            string wrong = LootCase.Site(_planet, _terrain, TestSites.LootFirst, _hangar, out first, out anchor);
            if (wrong != null)
                return wrong;
            wrong = LootCase.Site(_planet, _terrain, TestSites.LootSecond, _hangar, out second, out scattered);
            if (wrong != null)
                return wrong;

            scattered.Kind = PieceKind.Scatter;
            scattered.Parent = 0;
            LootCase.Note(Name, "the hangars stand at spot " + anchor.Spot + " of the first site and " + scattered.Spot + " of the second");
            plan = new ClusterPlan { Site = first.Origin, Centre = first.Origin, Up = first.Up, Radius = 10 };
            plan.Pieces.Add(anchor);
            plan.Pieces.Add(scattered);
            return null;
        }

        // Spawns the plan through the case's runner and waits for its job's end: done, every
        // piece in the world, and the cluster in the queue in the job's callback, whose table
        // tick is the part's T.
        private IEnumerable<string> Spawned(ClusterPlan plan, string what)
        {
            _addedAt = -1;
            _firstLine = _lines.Count;
            bool done = false, due = false;
            SpawnJob job = _runner.Spawn(plan, _founder, ended =>
            {
                done = true;
                _addedAt = _table.Now;
                due = _queue.IsPending(ended.Cluster);
            });
            _jobs.Add(job);
            _cluster = job.Cluster;
            int start = _tick;
            while (!done)
            {
                if (_tick - start > LootCase.MostTicksToSpawn)
                {
                    yield return "the job of " + what + " has not ended after " + LootCase.MostTicksToSpawn + " ticks: " + job.State + " (" + string.Join("; ", job.Failures) + ")";
                    yield break;
                }

                yield return null;
            }

            if (job.State != SpawnState.Done || Added(job) != plan.Pieces.Count)
            {
                yield return "the job of " + what + " is " + job.State + " with the outcomes " + string.Join(", ", job.Outcomes) + " (" + string.Join("; ", job.Failures) + "), expected done with every piece added";
                yield break;
            }

            if (!due)
            {
                yield return "in the job's callback the cluster " + _cluster + " of " + what + " was not pending in the case's queue";
                yield break;
            }

            LootCase.Note(Name, "cluster " + _cluster + ", " + what + ": its job ended at table tick " + _addedAt + " (T)");
        }

        private static int Added(SpawnJob job)
        {
            int added = 0;
            foreach (PieceOutcome outcome in job.Outcomes)
            {
                if (outcome == PieceOutcome.Added)
                    added++;
            }

            return added;
        }

        // The hangar of the piece, its Freight blocks found on the piece's grids, each with what
        // the prefab gives. Null, or what is wrong.
        private string Hangar(ClusterRecord record, int piece, out IMySlimBlock freight2, out IMySlimBlock freight3)
        {
            freight2 = freight3 = null;
            if (record == null || record.Placing)
                return "at T+" + Since() + " the record of cluster " + _cluster + " is " + (record == null ? "not live" : "being placed");

            freight2 = LootCase.Find(record, piece, LootCase.Freight2At, "CubeBlock", "Freight2");
            freight3 = LootCase.Find(record, piece, LootCase.Freight3At, "CubeBlock", "Freight3");
            if (freight2 == null || freight3 == null)
                return "the grids of piece " + piece + " lack " + (freight2 == null ? "Freight2 at " + LootCase.Freight2At : "Freight3 at " + LootCase.Freight3At) + ": " + Grids(record);

            string contents2 = LootCase.Contents(LootCase.Inventory(freight2)), contents3 = LootCase.Contents(LootCase.Inventory(freight3));
            if (contents2 != LootCase.Freight2Prefab || contents3 != LootCase.Freight3Prefab)
                return "at T+" + Since() + " piece " + piece + "'s Freight2 holds " + contents2 + " and Freight3 " + contents3 + ", expected what the prefab gives: " + LootCase.Freight2Prefab + " and " + LootCase.Freight3Prefab;
            return null;
        }

        // Waits for the queue to be through with the part's cluster.
        private IEnumerable<string> LootDone()
        {
            int start = _tick;
            while (_queue.IsPending(_cluster))
            {
                if (_tick - start > MostTicksForLoot)
                {
                    yield return "the cluster " + _cluster + " is still pending in the case's queue after " + MostTicksForLoot + " ticks";
                    yield break;
                }

                yield return null;
            }
        }

        // Every grid of the part closed and gone from the world, its record ended, nothing in
        // the queue, and one more update before a site is used again.
        private IEnumerable<string> Cleared(string what)
        {
            _watched.Clear();
            LootCase.Sweep(_before);
            int start = _tick;
            while (Remaining() > 0)
            {
                if (_tick - start > MostTicksToClose)
                {
                    yield return Remaining() + " grids of " + what + " are still in the world " + MostTicksToClose + " ticks after they were closed";
                    yield break;
                }

                LootCase.Sweep(_before);
                yield return null;
            }

            yield return null;
            if (_table.Cluster(_cluster) != null || _queue.Pending != 0)
                yield return "with the grids of " + what + " gone, its record is " + (_table.Cluster(_cluster) != null ? "live" : "gone") + " and the case's queue has " + _queue.Pending + " clusters";
        }

        // The grids that were not in the world when the case began, those closing included.
        private int Remaining()
        {
            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid && !_before.Contains(entity.EntityId));
            return entities.Count;
        }

        // --- what the part sees -------------------------------------------------------------

        // An inventory the part watches: what it held at the last look, and the tick from T at
        // which it first changed (-1 while it has not).
        private sealed class Watched
        {
            public string Label;
            public IMySlimBlock Slim;
            public string Last;
            public long ChangedAt = -1;
        }

        private Watched Watch(string label, IMySlimBlock slim)
        {
            var watched = new Watched { Label = label, Slim = slim, Last = Read(slim) };
            _watched.Add(watched);
            return watched;
        }

        // After the queue's update: each watched inventory that changed, and each new line,
        // noted with its tick from T.
        private void Watch()
        {
            if (_addedAt < 0)
                return;

            long at = Since();
            foreach (Watched watched in _watched)
            {
                string now = Read(watched.Slim);
                if (now == watched.Last)
                    continue;
                watched.Last = now;
                if (watched.ChangedAt < 0)
                    watched.ChangedAt = at;
                LootCase.Note(Name, "T+" + at + ", after the queue's update: " + watched.Label + " now holds " + now);
            }

            while (_lineAt.Count < _lines.Count)
            {
                _lineAt.Add(at);
                LootCase.Note(Name, "T+" + at + ", after the queue's update: the queue wrote: " + _lines[_lineAt.Count - 1]);
            }
        }

        private static string Read(IMySlimBlock slim)
        {
            if (slim.FatBlock == null || slim.FatBlock.MarkedForClose)
                return "(gone)";
            return LootCase.Contents(LootCase.Inventory(slim));
        }

        // Ticks of the table since the part's T.
        private long Since()
        {
            return _addedAt < 0 ? -1 : _table.Now - _addedAt;
        }

        // Null when the inventory first changed at T plus that many ticks.
        private static string Ticks(Watched watched, long expected)
        {
            if (watched.ChangedAt == expected)
                return null;
            return watched.Label + " first changed at " + (watched.ChangedAt < 0 ? "no tick" : "T+" + watched.ChangedAt) + ", expected T+" + expected;
        }

        // Null when the part's lines are exactly the cluster's summary line with that text,
        // written at T plus that many ticks.
        private string Line(string counts, long expected)
        {
            string line = "Scrapyard: loot: cluster " + _cluster + ": " + counts;
            _expectedLines.Add(line);
            int count = _lines.Count - _firstLine;
            List<string> lines = _lines.GetRange(_firstLine, count);
            if (count != 1 || lines[0] != line)
                return "the queue wrote " + count + " lines for cluster " + _cluster + ": " + string.Join(" | ", lines) + "; expected the one line '" + line + "'";
            long at = _lineAt.Count > _firstLine ? _lineAt[_firstLine] : -1;
            if (at != expected)
                return "the queue wrote the line of cluster " + _cluster + " at T+" + at + ", expected T+" + expected;
            return null;
        }

        // "piece 0 grid 0 (1001), piece 0 grid -1 (1002)"
        private static string Grids(ClusterRecord record)
        {
            var grids = new List<string>();
            foreach (TrackedGrid grid in record.Grids)
                grids.Add("piece " + grid.Piece + " grid " + grid.Grid + " (" + grid.EntityId + (grid.Claimed ? ", claimed" : "") + ")");
            return grids.Count == 0 ? "no grid" : string.Join(", ", grids);
        }

        // --- the end ------------------------------------------------------------------------

        // The case's jobs cancelled, its tracker, runner and queue unloaded and its grids
        // closed, each whatever the one before threw.
        private void Close()
        {
            var steps = new List<Action>();
            foreach (SpawnJob job in _jobs)
            {
                SpawnJob each = job;
                steps.Add(() => each.Cancel());
            }

            steps.Add(() =>
            {
                if (_tracker != null)
                    _tracker.Unload();
            });
            steps.Add(() =>
            {
                if (_runner != null)
                    _runner.Unload();
            });
            steps.Add(() =>
            {
                if (_queue != null)
                    _queue.Unload();
            });
            steps.Add(() =>
            {
                if (_counted)
                    LootCase.Sweep(_before);
            });
            try
            {
                Calls.Each(steps.Count, i => steps[i]());
            }
            catch (Exception e)
            {
                Fail("closing the case's grids threw: " + e);
            }

            // With the queue unloaded, the whole log of the case's world and queue: exactly
            // the three parts' summary lines, in order. A line written after a part's own
            // check, or by the unload, shows here.
            LootCase.Note(Name, "the whole log of the case's queue and world: " + (_lines.Count == 0 ? "no line" : string.Join(" | ", _lines)));
            if (_failure != null)
                return;
            bool same = _expectedLines.Count == 3 && _lines.Count == _expectedLines.Count;
            for (int i = 0; same && i < _lines.Count; i++)
                same = _lines[i] == _expectedLines[i];
            if (!same)
                Fail("the case's queue and world wrote " + _lines.Count + " lines in all: " + string.Join(" | ", _lines) + "; expected the three parts' summary lines alone, in order: " + string.Join(" | ", _expectedLines));
        }

        // True once no grid of the case is left in the world; while some are, or they could
        // not be listed, they are swept again each tick, and at the deadline the case fails
        // with them.
        private bool Left()
        {
            if (!_counted)
                return true;

            int left;
            try
            {
                _sweepFailure = null;
                if (LootCase.Mine(_before).Count > 0)
                    LootCase.Sweep(_before);
                left = LootCase.Mine(_before).Count;
            }
            catch (Exception e)
            {
                _sweepFailure = e.ToString();
                left = -1;
            }

            if (left == 0)
                return true;
            if (_tick - _leftAt <= MostTicksToLeave)
                return false;

            Fail(MostTicksToLeave + " ticks after the case began to leave, " + (left < 0 ? "the case's grids could not be listed and swept" : left + " grids of the case were still in the world")
                + (_sweepFailure == null ? "" : " (the last sweep threw: " + _sweepFailure + ")"));
            return true;
        }

        private void Fail(string why)
        {
            _failure = _failure == null ? why : _failure + "; " + why;
        }
    }
}
