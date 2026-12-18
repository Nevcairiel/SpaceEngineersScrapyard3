using System;
using System.Collections.Generic;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Loot;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Spawning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// The loot through the session: the session's runner hands a cluster to the session's
    /// queue before its job's callback, /sy clusters says its loot is due until the queue is
    /// through with it, and its containers then hold what the case's rule sets say. Two
    /// hangars, one after the other: one whose Freight blocks a processing rule clears before
    /// the spawn, and two rules that fill both, one with ice and one with grain, each with a
    /// datapad from one set of two stories; then one without clearing, and one rule that adds
    /// ice to half of them, the other keeping what the prefab gives. The turret, which no
    /// rule names, is left as it was. The case's rule sets and datapad set are in the session's registry only
    /// while it runs; it updates nothing of the session and unloads nothing of it.
    /// </summary>
    public sealed class LootFilledTest : IGameTest, IAbandonableGameTest
    {
        private const string Mod = "ScrapyardTests";

        // The game's own type: one kind, grain, one of it (read, ContainerTypes.sbc).
        private const string GrainType = "GrainPlant";

        private const string Ice = "Ore/Ice";
        private const string Grain = "PhysicalObject/Grain";
        private const string Datapad = "Datapad/Datapad";
        private const string LootDue = "[loot due]";

        // How long the case waits for the queue to be through with a cluster, and at its end
        // for its clusters to leave the queue once their grids are closed.
        private const int MostTicksForLoot = 300;
        private const int MostTicksToLeave = 300;

        // The two stories of the case's set.
        private static readonly string[] Titles = { "Loot-filled: the first story", "Loot-filled: the second story" };
        private static readonly string[] Bodies = { "Day 1.\nThe silo is full.", "Day 2.\n\nThe silo is empty again." };

        private readonly HashSet<long> _before = new HashSet<long>();

        // The grids before the case were all taken: only then are the others the case's to close.
        private bool _counted;
        private IEnumerator<string> _run;
        private MyPlanet _planet;
        private PlanetTerrain _terrain;
        private long _founder;
        private int _tick;

        private readonly List<SpawnJob> _jobs = new List<SpawnJob>();
        private readonly List<long> _clusters = new List<long>();

        // What the case put into the session's registry, to be taken out again exactly.
        private readonly List<string> _ruleSets = new List<string>();
        private readonly List<string> _datapadSets = new List<string>();

        // Set once the case's steps have ended: why it failed, or null; and when it began to leave.
        private bool _leaving;
        private string _failure;
        private int _leftAt;

        // What the last sweep while leaving threw; reported only if grids are still left, or
        // could not be listed, at the deadline.
        private string _sweepFailure;

        public string Name
        {
            get { return "loot-filled"; }
        }

        // Two spawns and their loot, each with a few ticks around them, and the end.
        public int TimeoutTicks
        {
            get { return 2 * (LootCase.MostTicksToSpawn + MostTicksForLoot + 20) + MostTicksToLeave + 100; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _tick = context.Tick;
            if (!_leaving)
            {
                try
                {
                    if (_run == null)
                        _run = Run().GetEnumerator();
                    bool more = _run.MoveNext();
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
        // it has run. The second stage cannot wait here for the grids and the queue, so the
        // sets go at once, as Left() takes them out at its deadline: the run has failed.
        public void Abandon()
        {
            if (!_leaving)
                Close();
            RemoveSets();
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

            StructureDef first, second;
            wrong = AddContent(out first, out second);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            // Cleared before the spawn: ice in one Freight block, grain in the other, a story with each.
            var spawn = new Spawned();
            foreach (string step in SpawnAndFill(first, TestSites.LootFirst, "[]", "[]", spawn))
                yield return step;
            if (spawn.Record == null)
                yield return "the first hangar's spawn and fill gave no result";
            wrong = FirstFilled(spawn);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            // What the prefab gives and ice in one, what the prefab gives alone in the other.
            spawn = new Spawned();
            foreach (string step in SpawnAndFill(second, TestSites.LootSecond, LootCase.Freight2Prefab, LootCase.Freight3Prefab, spawn))
                yield return step;
            if (spawn.Record == null)
                yield return "the second hangar's spawn and fill gave no result";
            wrong = SecondFilled(spawn);
            if (wrong != null)
                yield return wrong;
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
            if (ScrapyardSession.Content == null || ScrapyardSession.Prefabs == null || ScrapyardSession.Spawns == null || ScrapyardSession.Tracking == null
                || ScrapyardSession.Loot == null || ScrapyardSession.Commands == null)
                return "the session has no registry, prefab loader, runner, tracker, loot queue or command server";

            long? founder = new GameFactions().FounderOf("SCRAP");
            if (founder == null || founder == 0)
                return "the world has no faction SCRAP with a founder";
            _founder = founder.Value;
            _terrain = new PlanetTerrain(_planet);
            return null;
        }

        // The case's rule sets and its datapad set, in the session's registry, and a hangar of
        // the case's own for each rule set, the first with its Freight blocks cleared by
        // processing. Nothing is added when one of the keys is taken.
        private string AddContent(out StructureDef first, out StructureDef second)
        {
            first = second = null;
            ContentRegistry content = ScrapyardSession.Content;
            var stories = new DatapadSet { Mod = Mod, Id = "LootFilledStories" };
            for (int i = 0; i < Titles.Length; i++)
                stories.Entries.Add(new DatapadEntry { Title = Titles[i], Body = Bodies[i] });

            var both = new LootRuleSet { Mod = Mod, Id = "LootFilledBoth" };
            both.Rules.Add(new LootRule { Number = 1, Container = LootCase.IceType, Blocks = Freights(), Count = new IntRange(1, 1), Datapads = Drop(stories) });
            both.Rules.Add(new LootRule { Number = 2, Container = GrainType, Blocks = Freights(), Fraction = 1, Datapads = Drop(stories) });

            var half = new LootRuleSet { Mod = Mod, Id = "LootFilledHalf" };
            half.Rules.Add(new LootRule { Number = 1, Container = LootCase.IceType, Blocks = Freights(), Fraction = 0.5f });

            if (content.DatapadSets.ContainsKey(stories.Key) || content.LootRuleSets.ContainsKey(both.Key) || content.LootRuleSets.ContainsKey(half.Key))
                return "the session's registry has one of the case's keys already: " + stories.Key + ", " + both.Key + ", " + half.Key;

            // The Freight blocks are cube blocks, not cargo containers: cleared by their subtypes.
            var clear = new ProcessingRuleSet();
            clear.ClearInventories.Add(new ClearInventoriesRule { Subtype = "Freight2" });
            clear.ClearInventories.Add(new ClearInventoriesRule { Subtype = "Freight3" });

            string wrong;
            first = LootCase.HangarStructure(clear, out wrong);
            if (first == null)
                return wrong;
            second = LootCase.HangarStructure(out wrong);
            if (second == null)
                return wrong;
            first.Loot = both.Key;
            second.Loot = half.Key;

            content.DatapadSets.Add(stories.Key, stories);
            _datapadSets.Add(stories.Key);
            content.LootRuleSets.Add(both.Key, both);
            _ruleSets.Add(both.Key);
            content.LootRuleSets.Add(half.Key, half);
            _ruleSets.Add(half.Key);
            return null;
        }

        private static List<BlockMatch> Freights()
        {
            return new List<BlockMatch>
            {
                new BlockMatch { Type = "CubeBlock", Subtype = "Freight2" },
                new BlockMatch { Type = "CubeBlock", Subtype = "Freight3" },
            };
        }

        private static DatapadDrop Drop(DatapadSet set)
        {
            return new DatapadDrop { From = set.Key, Chance = 1, Count = new IntRange(1, 1) };
        }

        // A hangar spawned and filled through the session, and what the case saw of it.
        private sealed class Spawned
        {
            public ClusterRecord Record;
            public IMySlimBlock Freight2;
            public IMySlimBlock Freight3;
            public IMySlimBlock Turret;
            public string Freight2Before;
            public string Freight3Before;
            public string TurretBefore;
        }

        // The hangar at the site through the session's runner. What the job's callback finds
        // is noted there and checked here; while the loot is due, the list says so and the
        // Freight blocks hold what is given here, the turret what the prefab gives; then the
        // case waits for the queue to be through with the cluster, and the list no longer
        // says so.
        private IEnumerable<string> SpawnAndFill(StructureDef structure, Vector3D direction, string freight2Due, string freight3Due, Spawned spawned)
        {
            MapFrame frame;
            PlannedPiece piece;
            string wrong = LootCase.Site(_planet, _terrain, direction, structure, out frame, out piece);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            LootCase.Note(Name, "the hangar of '" + structure.Loot + "' stands at spot " + piece.Spot + " of its site");
            ClusterTable table = ScrapyardSession.Tracking.Table;
            LootQueue loot = ScrapyardSession.Loot;
            var plan = new ClusterPlan { Site = frame.Origin, Centre = frame.Origin, Up = frame.Up, Radius = 10 };
            plan.Pieces.Add(piece);
            bool done = false, dueAtDone = false, placedAtDone = false;
            SpawnJob job = ScrapyardSession.Spawns.Spawn(plan, _founder, ended =>
            {
                done = true;
                dueAtDone = loot.IsPending(ended.Cluster);
                ClusterRecord atDone = table.Cluster(ended.Cluster);
                placedAtDone = atDone != null && !atDone.Placing;
            });
            _jobs.Add(job);
            _clusters.Add(job.Cluster);
            int start = _tick;
            while (!done)
            {
                if (_tick - start > LootCase.MostTicksToSpawn)
                {
                    yield return "the hangar's job has not ended after " + LootCase.MostTicksToSpawn + " ticks: " + job.State + " (" + string.Join("; ", job.Failures) + ")";
                    yield break;
                }

                yield return null;
            }

            long id = job.Cluster;
            if (job.State != SpawnState.Done)
            {
                yield return "the hangar's job is " + job.State + " (" + string.Join("; ", job.Failures) + ")";
                yield break;
            }

            if (!dueAtDone || !placedAtDone)
            {
                yield return "in the job's callback the cluster " + id + " was " + (dueAtDone ? "" : "not ") + "pending in the session's queue and its record "
                    + (placedAtDone ? "placed" : "not there or not placed") + ": the runner hands a job to the queue before its callback";
                yield break;
            }

            // Within the queue's wait: the cluster is still pending.
            ClusterRecord record = table.Cluster(id);
            if (record == null || !loot.IsPending(id))
            {
                yield return "after the job's callback the cluster " + id + " is " + (record == null ? "not in the table" : "no longer pending") + ", before the case could look";
                yield break;
            }

            spawned.Freight2 = LootCase.Find(record, LootCase.Freight2At, "CubeBlock", "Freight2");
            spawned.Freight3 = LootCase.Find(record, LootCase.Freight3At, "CubeBlock", "Freight3");
            spawned.Turret = LootCase.Find(record, LootCase.TurretAt, "InteriorTurret", "LargeInteriorTurret");
            if (spawned.Freight2 == null || spawned.Freight3 == null || spawned.Turret == null)
            {
                yield return "the hangar's grids lack " + (spawned.Freight2 == null ? "Freight2 at " + LootCase.Freight2At : spawned.Freight3 == null ? "Freight3 at " + LootCase.Freight3At : "the turret at " + LootCase.TurretAt);
                yield break;
            }

            // While the loot is due: the Freight blocks as the processing left them, the turret
            // as the prefab gives it.
            spawned.Freight2Before = LootCase.Contents(LootCase.Inventory(spawned.Freight2));
            spawned.Freight3Before = LootCase.Contents(LootCase.Inventory(spawned.Freight3));
            spawned.TurretBefore = LootCase.Contents(LootCase.Inventory(spawned.Turret));
            LootCase.Note(Name, "cluster " + id + " while its loot is due: Freight2 " + spawned.Freight2Before + ", Freight3 " + spawned.Freight3Before + ", the turret " + spawned.TurretBefore);
            if (spawned.Freight2Before != freight2Due || spawned.Freight3Before != freight3Due || spawned.TurretBefore != LootCase.TurretPrefab)
            {
                yield return "while the loot of cluster " + id + " is due, Freight2 holds " + spawned.Freight2Before + ", Freight3 " + spawned.Freight3Before + " and the turret " + spawned.TurretBefore
                    + ", expected " + freight2Due + ", " + freight3Due + " and what the prefab gives, " + LootCase.TurretPrefab;
                yield break;
            }

            string line;
            wrong = ListLine(id, out line);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            if (!loot.IsPending(id))
            {
                yield return "the cluster " + id + " left the queue while the case looked at it, before it could tell whether the list's line was right";
                yield break;
            }

            if (line.IndexOf(LootDue, StringComparison.Ordinal) < 0)
            {
                yield return "while its loot is due, the list's line of cluster " + id + " lacks " + LootDue + ": " + line;
                yield break;
            }

            start = _tick;
            while (loot.IsPending(id))
            {
                if (_tick - start > MostTicksForLoot)
                {
                    yield return "the cluster " + id + " is still pending in the session's queue after " + MostTicksForLoot + " ticks";
                    yield break;
                }

                yield return null;
            }

            record = table.Cluster(id);
            if (record == null)
            {
                yield return "the cluster " + id + " ended while its loot was filled";
                yield break;
            }

            wrong = ListLine(id, out line);
            if (wrong != null)
            {
                yield return wrong;
                yield break;
            }

            if (line.IndexOf(LootDue, StringComparison.Ordinal) >= 0)
            {
                yield return "once the queue is through with it, the list's line of cluster " + id + " still has " + LootDue + ": " + line;
                yield break;
            }

            string turret = LootCase.Contents(LootCase.Inventory(spawned.Turret));
            if (turret != spawned.TurretBefore)
            {
                yield return "the turret, which no rule names, holds " + turret + ", expected what the prefab gives, " + spawned.TurretBefore;
                yield break;
            }

            spawned.Record = record;
        }

        // The one line of /sy clusters, run as the server itself, that is the cluster's.
        private static string ListLine(long id, out string line)
        {
            var replies = new List<string>();
            ScrapyardSession.Commands.Run("/sy clusters", 0, body => replies.AddRange(body.Split('\n')));
            string prefix = "#" + id + ": ";
            List<string> lines = replies.FindAll(reply => reply.StartsWith(prefix, StringComparison.Ordinal));
            line = lines.Count == 1 ? lines[0] : null;
            return lines.Count == 1 ? null : "/sy clusters has " + lines.Count + " lines of cluster " + id + ", expected one: " + string.Join(" | ", replies);
        }

        // One Freight block holds ice and a story, the other grain and the other story, and
        // nothing else; either way round.
        private string FirstFilled(Spawned spawned)
        {
            MyInventory freight2 = LootCase.Inventory(spawned.Freight2);
            MyInventory freight3 = LootCase.Inventory(spawned.Freight3);
            LootCase.Note(Name, "the first hangar filled: Freight2 " + LootCase.Contents(freight2) + ", Freight3 " + LootCase.Contents(freight3));

            string kind2, kind3;
            int story2, story3;
            string wrong = WithStory(freight2, out kind2, out story2);
            if (wrong != null)
                return "Freight2 " + wrong;
            wrong = WithStory(freight3, out kind3, out story3);
            if (wrong != null)
                return "Freight3 " + wrong;

            bool iceAndGrain = (kind2 == Ice && kind3 == Grain) || (kind2 == Grain && kind3 == Ice);
            if (!iceAndGrain || story2 == story3)
            {
                return "Freight2 holds " + LootCase.Contents(freight2) + " and Freight3 " + LootCase.Contents(freight3)
                    + ", expected ice in one and grain in the other, each with another of the set's two stories";
            }

            return null;
        }

        // The inventory holds exactly two items: one of ice or grain above 0, and one datapad
        // whose title and text are one of the set's stories, whole. Null, or what is wrong.
        private static string WithStory(MyInventory inventory, out string kind, out int story)
        {
            kind = null;
            story = -1;
            List<MyPhysicalInventoryItem> items = inventory.GetItems();
            string contents = LootCase.Contents(inventory);
            if (items.Count != 2)
                return "holds " + contents + ", expected two items: ice or grain, and a datapad";

            foreach (MyPhysicalInventoryItem item in items)
            {
                string type = LootCase.TypeOf(item);
                if (type == Datapad)
                {
                    var pad = item.Content as MyObjectBuilder_Datapad;
                    story = pad == null || item.Amount != 1 ? -1 : Array.IndexOf(Titles, pad.Name);
                    if (story < 0 || pad.Data != Bodies[story])
                        return "holds " + contents + ", whose datapad is not one of the set's stories, whole and alone";
                }
                else if ((type == Ice || type == Grain) && item.Amount > 0)
                {
                    kind = type;
                }
            }

            return kind == null || story < 0 ? "holds " + contents + ", expected ice or grain, and a datapad" : null;
        }

        // Exactly one Freight block holds what the prefab gave it and ice, the other exactly
        // what the prefab gave it.
        private string SecondFilled(Spawned spawned)
        {
            MyInventory freight2 = LootCase.Inventory(spawned.Freight2);
            MyInventory freight3 = LootCase.Inventory(spawned.Freight3);
            LootCase.Note(Name, "the second hangar filled: Freight2 " + LootCase.Contents(freight2) + ", Freight3 " + LootCase.Contents(freight3));

            bool ice2 = LootCase.WithIce(freight2, spawned.Freight2Before), ice3 = LootCase.WithIce(freight3, spawned.Freight3Before);
            bool kept2 = LootCase.Contents(freight2) == spawned.Freight2Before, kept3 = LootCase.Contents(freight3) == spawned.Freight3Before;
            if (!((ice2 && kept3) || (kept2 && ice3)))
                return "Freight2 holds " + LootCase.Contents(freight2) + " and Freight3 " + LootCase.Contents(freight3) + ", expected ice added in one to what the prefab gave, "
                    + spawned.Freight2Before + " or " + spawned.Freight3Before + ", and the other as the prefab gave it";
            return null;
        }

        // --- the end ------------------------------------------------------------------------

        // The case's jobs cancelled and its grids closed, whatever came before; their records
        // end in the session's next updates and its queue takes them out.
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
        }

        // True once the case has left: no grid of its own left in the world, none of its
        // clusters pending in the session's queue, then its sets out of the registry. While
        // grids are left, or they could not be listed, they are swept again each tick. At the
        // deadline the case fails with what is left, grids and pending clusters, and its sets
        // are taken out all the same, also from under the queue (the run has failed then anyway).
        private bool Left()
        {
            int grids = 0;
            try
            {
                _sweepFailure = null;
                if (_counted && LootCase.Mine(_before).Count > 0)
                    LootCase.Sweep(_before);
                if (_counted)
                    grids = LootCase.Mine(_before).Count;
            }
            catch (Exception e)
            {
                _sweepFailure = e.ToString();
                grids = -1;
            }

            LootQueue loot = ScrapyardSession.Loot;
            List<long> pending = loot == null ? new List<long>() : _clusters.FindAll(loot.IsPending);
            if (grids != 0 || pending.Count > 0)
            {
                if (_tick - _leftAt <= MostTicksToLeave)
                    return false;

                var left = new List<string>();
                if (grids != 0)
                    left.Add((grids < 0 ? "the case's grids could not be listed and swept" : grids + " grids of the case were still in the world") + (_sweepFailure == null ? "" : " (the last sweep threw: " + _sweepFailure + ")"));
                if (pending.Count > 0)
                    left.Add("the clusters " + string.Join(", ", pending) + " were still pending in the session's queue, and the case's sets were taken out of the registry all the same");
                Fail(MostTicksToLeave + " ticks after the case began to leave, " + string.Join("; ", left));
            }

            try
            {
                RemoveSets();
            }
            catch (Exception e)
            {
                Fail("taking the case's sets out of the registry threw: " + e);
            }

            return true;
        }

        // Takes the sets the case added out of the session's registry. Only what was added
        // is listed, so this holds at any point of the case and does nothing a second time.
        private void RemoveSets()
        {
            ContentRegistry content = ScrapyardSession.Content;
            if (content != null)
            {
                foreach (string key in _ruleSets)
                    content.LootRuleSets.Remove(key);
                foreach (string key in _datapadSets)
                    content.DatapadSets.Remove(key);
            }

            _ruleSets.Clear();
            _datapadSets.Clear();
        }

        private void Fail(string why)
        {
            _failure = _failure == null ? why : _failure + "; " + why;
        }
    }
}
