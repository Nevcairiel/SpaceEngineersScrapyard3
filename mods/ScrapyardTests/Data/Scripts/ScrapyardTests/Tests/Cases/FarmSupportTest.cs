using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Authoring;
using Scrapyard.Game.Directing;
using Scrapyard.Game.Planning;
using Scrapyard.Game.Spawning;
using VRage;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Tests.Cases
{
    // The real Farm floor, truck and dumpster at the planet site from PinExportTest.
    // Test the live grids and the same grids with the original definition frames.
    public sealed class FarmSupportTest : IGameTest, IAbandonableGameTest
    {
        public string Name => "farm-support";
        public int TimeoutTicks => 480;
        private readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        private readonly ClusterRecord _record = new ClusterRecord { Id = 1, Grids = new List<TrackedGrid>() };
        private PlanJob _job;
        private int _born;

        public GameTestStatus Update(GameTestContext context)
        {
            try
            {
                if (_job == null)
                {
                    var planet = ClusterPlansTest.FindPlanet();
                    var terrain = new PlanetTerrain(planet);
                    var site = planet.WorldMatrix.Translation +
                        Vector3D.Normalize(TestSites.Farm) * planet.AverageRadius;
                    var registry = ScrapyardSession.Content;
                    var roll = ClusterRoll.Roll(registry, registry.Themes["ScrapyardExample/Farm"], terrain.Info, 110);
                    _job = new PlanJob(roll, terrain, site);
                }
                if (_grids.Count == 0)
                {
                    if (_job.Step(64) == PlanState.Running) return GameTestStatus.Running;
                    if (_job.State != PlanState.Planned) throw new InvalidOperationException(_job.Rejection);
                    Add(0, "Hangar #01");
                    Add(2, "Dumpster #01");
                    Add(3, "KCLang Truck #03");
                    _born = context.Tick;
                }
                int age = context.Tick - _born;
                if (age == 150 || age == 360)
                {
                    Check(age, false);
                    Check(age, true);
                }
                if (age == 360) Cleanup();
                if (age < 365) return GameTestStatus.Running;
                foreach (var grid in _grids)
                    if (!grid.Closed) throw new InvalidOperationException("Farm fixture survived.");
                return GameTestStatus.Passed;
            }
            catch (Exception ex)
            {
                context.Message = ex.Message;
                MyLog.Default.WriteLineAndConsole("ScrapyardTests: farm-support failed " + ex);
                Cleanup();
                return GameTestStatus.Failed;
            }
        }

        public void Abandon()
        {
            Cleanup();
        }

        private void Add(int index, string name)
        {
            var piece = _job.Plan.Pieces[index];
            var definition = piece.Structure;
            if (definition.Prefab != "(NPC-SY) " + name) throw new InvalidOperationException("Expected " + name);
            var prefabs = ScrapyardSession.Prefabs;
            var source = prefabs.Acquire(definition.Prefab);
            try
            {
                var built = PieceBuilder.Build(definition, source);
                if (built.Failure != null || built.Grids.Length != 1) throw new InvalidOperationException("Building " + name);
                var grid = built.Grids[0];
                var world = built.ReferenceToPiece * piece.World;
                grid.PositionAndOrientation = new MyPositionAndOrientation(world.Translation, world.Forward, world.Up);
                grid.CreatePhysics = true;
                grid.PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows;
                MyAPIGateway.Entities.RemapObjectBuilder(grid);
                var placed = (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
                _grids.Add(placed);
                _record.Grids.Add(new TrackedGrid { Piece = index, Grid = 0, Structure = definition.Key, EntityId = placed.EntityId });
            }
            finally { prefabs.Release(definition.Prefab); }
        }

        private static SelectionRay Aim(SelectionWorld world, SelectionOwner owner, IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            var up = grid.WorldMatrix.Up;
            blocks.Sort((a, b) => b.Max.Y.CompareTo(a.Max.Y));
            for (int i = 0; i < Math.Min(blocks.Count, 16); i++)
            {
                var ray = new SelectionRay(grid.GridIntegerToWorld(blocks[i].Max) + up * (grid.GridSize * 0.8), -up);
                LiveGroup target;
                Vector3D end;
                if (ray.End(out end) && world.Pick(owner, ray.Origin, end, out target) == null && target.Hit == grid.EntityId)
                    return ray;
            }
            throw new InvalidOperationException("No clear aim on " + grid.DisplayName);
        }

        private void Check(int age, bool tracked)
        {
            var player = new object();
            var access = new SelectionAccess(() => 1, () => false, id => player, id => true, id => null);
            var owner = access.Local();
            var planets = new GameDirectorWorld(null);
            var world = new SelectionWorld(access, planets, ScrapyardSession.Content);
            var table = tracked ? new ClusterTable(0, 2, new[] { _record }, new EndedCluster[0]) : new ClusterTable();
            var service = new SelectionService(world, ScrapyardSession.Content, table);
            try
            {
                var parent = service.From(owner, Aim(world, owner, _grids[0]));
                if (parent.Failure != null) throw new InvalidOperationException(parent.Failure);
                for (int i = 1; i <= 2; i++)
                {
                    var grid = _grids[i];
                    var ray = Aim(world, owner, grid);
                    var result = service.Measure(owner, ray);
                    var s = result.Survey;
                    bool terrain = i == 1;
                    string detail = "farm-support tick " + age + " tracked=" + tracked + " " + grid.DisplayName + " " + (result.Failure ?? result.Reason) +
                        " speed=" + grid.Physics.Speed + " id=" + s?.SupportingGrid + " casts=" + s?.Casts;
                    MyLog.Default.WriteLineAndConsole("ScrapyardTests: " + detail);
                    if (s == null || result.Generation != parent.Generation || grid.Physics.Speed >= 0.02 ||
                        s.Kind != (terrain ? SupportKind.Terrain : SupportKind.Floor) ||
                        s.SupportingGrid != (terrain ? (long?)null : _grids[0].EntityId) || s.Samples > 24 || s.Casts > 72)
                        throw new InvalidOperationException(detail);
                    // Processing strips the dumpster's orientation marker.
                    // Its raw grid faces up, so ground has no heading to export.
                    if (terrain && !tracked)
                    {
                        if (result.Pin != null || result.Failure == null || !result.Failure.Contains("nearly vertical"))
                            throw new InvalidOperationException(detail);
                        continue;
                    }
                    if (result.Pin == null || result.Pin.Placement.OnGround != terrain)
                        throw new InvalidOperationException(detail);
                    if (tracked && !terrain && age == 360)
                        CheckTippedTruck(world, owner, ray, result.Child.Pose);
                    var manual = service.Measure(owner, ray, terrain ? PinMode.Ground : PinMode.Fixed);
                    if (manual.Pin == null || manual.Pin.Xml != result.Pin.Xml) throw new InvalidOperationException(detail);
                }
            }
            finally { service.Unload(); planets.Unload(); }
        }

        // Replay the Hangar B roll on a detached snapshot of the real processed truck.
        // Leave the actual fixture upright for the normal support and export checks.
        private static void CheckTippedTruck(SelectionWorld world, SelectionOwner owner, SelectionRay ray, PiecePose pose)
        {
            Vector3D end;
            LiveGroup truck;
            if (!ray.End(out end) || world.Pick(owner, ray.Origin, end, out truck) != null || truck.Grids.Count != 1)
                throw new InvalidOperationException("Missing truck snapshot");
            var tipped = MatrixD.CreateWorld(Vector3D.Zero,
                new Vector3D(0.004257233, -0.0000000708138046, -0.99999094),
                new Vector3D(-0.9703225, -0.241779238, -0.004130909));
            var grid = truck.Grids[0];
            grid.World = pose.Measure.Grids[pose.Reference].ToPiece * tipped;
            double low = SupportEnvelope.Lowest(truck, Vector3D.Zero, Vector3D.Up);
            var broad = SupportEnvelope.Project(truck, Vector3D.Zero, Vector3D.Right, Vector3D.Up, Vector3D.Backward);
            double difference = low - broad.Min.Y;
            MyLog.Default.WriteLineAndConsole("ScrapyardTests: farm-support tipped truck models=" +
                grid.Models.Count + " empty corner (m)=" + difference);
            if (grid.Models.Count < 2 || !(difference > 0.11 && difference < 0.13))
                throw new InvalidOperationException("Expected 121 mm of empty space below the tipped truck");
        }

        private void Cleanup()
        {
            foreach (var grid in _grids) if (!grid.Closed && !grid.MarkedForClose) grid.Close();
        }
    }
}
