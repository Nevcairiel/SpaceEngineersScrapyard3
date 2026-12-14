using System;
using System.Collections.Generic;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.AuthoringProbe
{
    // Extra component copied only into disposable offline test worlds.
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public sealed class TrialClock : MySessionComponentBase
    {
        private int _tick;
        private Probe.Trial _trial;
        private bool _local;
        private int _created;

        public override void BeforeStart()
        {
            var session = MyAPIGateway.Session;
            _local = session.IsServer && !MyAPIGateway.Utilities.IsDedicated && session.CreativeMode
                && session.OnlineMode == MyOnlineModeEnum.OFFLINE && session.Name == "SY11 Ground Local";
            if (_local)
                MyAPIGateway.Utilities.MessageEntered += Entered;
        }

        protected override void UnloadData()
        {
            if (_local)
                MyAPIGateway.Utilities.MessageEntered -= Entered;
        }

        private void Entered(string command, ref bool send)
        {
            if (command != "/sy11deck" && command != "/sy11cart") return;
            send = false;
            try
            {
                if (_created >= 4)
                {
                    MyAPIGateway.Utilities.ShowMessage("SY", "Four test rigs already placed. Reload the test save.");
                    return;
                }
                if (new Probe.Trial().Place(command == "/sy11deck")) _created++;
            }
            catch (Exception e) { MyLog.Default.WriteLineAndConsole("SY11Probe rig failed " + e); }
        }

        public override void UpdateBeforeSimulation()
        {
            if (++_tick == 30 && MyAPIGateway.Session.IsServer && MyAPIGateway.Utilities.IsDedicated
                && MyAPIGateway.Session.OnlineMode == MyOnlineModeEnum.OFFLINE
                && MyAPIGateway.Session.Name.StartsWith("SY11ProbeGround", StringComparison.Ordinal))
                _trial = new Probe.Trial();
            if (_trial != null && !_trial.Step(_tick - 30))
                _trial = null;
        }
    }

    public sealed partial class Probe
    {
        public sealed class Trial
        {
            private readonly List<IMyCubeGrid> _targets = new List<IMyCubeGrid>();
            private readonly List<IMyCubeGrid> _wheels = new List<IMyCubeGrid>();
            private MyPlanet _planet;

            public bool Place(bool deck)
            {
                var session = MyAPIGateway.Session;
                var player = session.Player;
                if (player == null || !session.IsUserAdmin(player.SteamUserId) ||
                    player.Character == null || player.Character.IsDead || session.Camera == null) return false;
                var camera = session.Camera.WorldMatrix;
                var hit = FirstHit(camera.Translation, camera.Translation + camera.Forward * 100, player.Character);
                if (hit == null || !(hit.HitEntity is MyVoxelBase))
                {
                    Show("Aim at bare terrain within 100 m.");
                    return false;
                }
                var area = new BoundingSphereD(hit.Position, 7);
                foreach (var e in MyAPIGateway.Entities.GetTopMostEntitiesInSphere(ref area))
                {
                    if (e is IMyCubeGrid || e is IMyCharacter)
                    {
                        Show("Aim at least 7 m clear of grids and people.");
                        return false;
                    }
                }
                float interference;
                Vector3D gravity = MyAPIGateway.Physics.CalculateNaturalGravityAt(hit.Position, out interference);
                if (gravity.LengthSquared() < 0.1) return false;
                var up = -Vector3D.Normalize(gravity);
                if (Vector3D.Dot(up, hit.Normal) < 0.98)
                {
                    Show("Choose flatter terrain.");
                    return false;
                }
                var right = Vector3D.Cross(camera.Forward, up);
                if (right.LengthSquared() < 0.01) right = Vector3D.Cross(camera.Up, up);
                var frame = MatrixD.CreateWorld(hit.Position, Vector3D.Normalize(right), up);
                if (deck) Plate("floor", frame, 0.15, 7, true);
                Vehicle(frame, deck ? "wheels" : "dirt");
                Show("Test cart placed. Let it settle, then select a wheel.");
                return true;
            }

            private static void Require(bool ok, string error)
            {
                if (!ok) throw new InvalidOperationException(error);
            }

            public bool Step(int age)
            {
                try
                {
                    if (age == 0)
                    {
                        Start();
                        Require(_targets.Count == 8 && _wheels.Count == 2, "Incomplete fixture");
                    }
                    if (age == 120 || age == 300)
                    {
                        foreach (var grid in _targets)
                        {
                            var s = new Survey();
                            s.Read(grid);
                            LogSurvey("trial " + age + " " + grid.DisplayName, s);
                            string name = grid.DisplayName;
                            if (name == "floor")
                            {
                                Require(grid.IsStatic && s.HasStatic && s.Mode == "ground" && s.Main == grid,
                                    "static deck needs ground placement");
                                Require(s.Attempts == 0 && s.Parts.Count == 1, "static deck sampled or joined its load");
                                continue;
                            }
                            Require(!s.HasStatic, name + " inherited static support");
                            bool car = name == "wheels" || name == "dirt";
                            string expected = name == "air" || name == "mixed" ? "uncertain" :
                                name == "slab" || name == "wheels" ? "fixed" : "ground";
                            Require(s.Mode == expected && s.Reason == null && s.Skipped > 0, name + " support");
                            Require(s.Attempts <= 24 && s.Parts.Count == (car ? 7 : 1), name + " sampling");
                            if (car) Require(s.Wheels == 6, name + " wheels");
                            if (expected == "fixed") Require(s.FloorAboveTerrain > 0, "no terrain behind floor");
                            if (name == "mixed") Require(s.Floor > 0 && s.Terrain > 0, "no mixed support");
                            if (name == "air") Require(s.Floor + s.Terrain == 0, "false contact");
                        }
                        foreach (var wheel in _wheels)
                        {
                            var s = new Survey();
                            var p = Vector3D.Transform(((Vector3D)wheel.Min + wheel.Max) * (wheel.GridSize * 0.5), wheel.WorldMatrix);
                            IMyCubeGrid main = null;
                            foreach (var target in _targets)
                            {
                                if (target.DisplayName != "wheels" && target.DisplayName != "dirt") continue;
                                if (Vector3D.DistanceSquared(p, target.WorldMatrix.Translation) < 100) main = target;
                            }
                            Require(main != null, "wheel not near fixture");
                            Log("wheel min=" + wheel.Min + " max=" + wheel.Max);
                            var right = main.WorldMatrix.Right;
                            if (Vector3D.Dot(p - main.WorldMatrix.Translation, right) < 0) right = -right;
                            var ray = FirstHit(p + right * 2, p - right * 0.6, null);
                            Log("wheel ray from outer side, dot up=" + Vector3D.Dot(right,wheel.WorldMatrix.Up)
                                + " hit=" + (ray == null ? "none" : ray.HitEntity.GetTopMostParent().DisplayName));
                            Require(ray != null && ray.HitEntity.GetTopMostParent() == wheel, "wheel ray missed");
                            Vector3I cell;
                            var block = HitBlock(wheel, ray, out cell);
                            Require(block != null && block.FatBlock is IMyWheel, "wheel block missed");
                            s.Read(wheel);
                            LogSurvey("trial " + age + " wheel " + wheel.DisplayName + " main=" + s.Main.DisplayName, s);
                            Require(s.Parts.Count == 7 && s.Wheels == 6 && _targets.Contains(s.Main),
                                "wrong group from subgrid");
                            Require(s.Mode == (s.Main.DisplayName == "dirt" ? "ground" : "fixed"),
                                "wheel selected different support");
                        }
                    }
                    if (age < 300) return true;
                    Log("trial done");
                }
                catch (Exception e) { Log("trial exception " + e); }
                return false;
            }

            private double Height(Vector3D p)
            {
                return (_planet.GetClosestSurfacePointGlobal(ref p) - _planet.WorldMatrix.Translation).Length();
            }

            private void Start()
            {
                var planets = new HashSet<IMyEntity>();
                MyAPIGateway.Entities.GetEntities(planets, e => e is MyPlanet);
                foreach (MyPlanet planet in planets)
                    if (planet.Generator.Id.SubtypeName == "EarthLike") _planet = planet;
                if (_planet == null) throw new Exception("Earth missing");
                Vector3D centre = _planet.WorldMatrix.Translation;
                bool slope = false;
                int flat = 0;
                for (int i = 0; i < 460 && (flat < 5 || !slope); i++)
                {
                    var p = centre + Vector3D.Normalize(new Vector3D(1, Math.Sin(0.06*i)*0.07, 0.003*i)) * _planet.AverageRadius;
                    p = _planet.GetClosestSurfacePointGlobal(ref p);
                    var up = Vector3D.Normalize(p - centre);
                    var forward = Vector3D.Normalize(Vector3D.Cross(up, Vector3D.Up));
                    var right = Vector3D.Cross(forward, up);
                    double rise = Math.Max(Math.Abs(Height(p + forward * 2) - Height(p - forward * 2)),
                        Math.Abs(Height(p + right * 2) - Height(p - right * 2)));
                    bool hillside = rise > 0.36 && rise < 0.9 && !slope;
                    if (!hillside && (rise > 0.245 || flat >= 5)) continue;
                    if (hillside) slope = true; else flat++;
                    string name = hillside ? "slope" : flat == 1 ? "terrain" : flat == 2 ? "slab" : flat == 3 ? "wheels" : flat == 4 ? "dirt" : "mixed";
                    Log("trial " + name + " rise over 4m=" + rise + " site=" + p);
                    var frame = MatrixD.CreateWorld(p, forward, up);
                    if (name == "slab" || name == "wheels")
                    {
                        var floor = Plate("floor", frame, 0.05, 7, true);
                        if (name == "wheels") _targets.Add(floor);
                        Log("floor static=" + floor.IsStatic);
                    }
                    if (name == "mixed")
                        Plate("half", frame, -0.20, 6, true);
                    if (name == "terrain")
                        _targets.Add(Plate("air", frame, 225, 1, false));
                    if (name == "wheels" || name == "dirt")
                        Vehicle(frame, name);
                    else
                        _targets.Add(Plate(name, frame, 1.05, 2, false));
                }
            }

            private IMyCubeGrid Plate(string name, MatrixD pose, double height, int n, bool stationary)
            {
                var grid = new MyObjectBuilder_CubeGrid {
                    GridSizeEnum = MyCubeSize.Small,
                    DisplayName = name,
                    IsStatic = stationary,
                    CreatePhysics = true,
                    PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.CastShadows,
                    PositionAndOrientation = new MyPositionAndOrientation(pose.Translation + pose.Up * height, pose.Forward, pose.Up)
                };
                for (int x = name == "half" ? 0 : -n; x <= n; x++)
                    for (int z = -n; z <= n; z++)
                        grid.CubeBlocks.Add(Armour(x, 0, z));
                MyAPIGateway.Entities.RemapObjectBuilder(grid);
                return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
            }

            private MyObjectBuilder_CubeBlock Armour(int x, int y, int z)
            {
                var b = new MyObjectBuilder_CubeBlock { SubtypeName = "SmallBlockArmorBlock", Min = new Vector3I(x,y,z) };
                b.BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
                return b;
            }

            private void Vehicle(MatrixD pose, string name)
            {
                var source = MyDefinitionManager.Static.GetPrefabDefinition("(NPC-SY) Rail Bridge 1A").CubeGrids;
                var builders = new List<MyObjectBuilder_EntityBase>();
                var baseGrid = (MyObjectBuilder_CubeGrid)source[1].Clone();
                baseGrid.CubeBlocks.RemoveAll(b => b.SubtypeName == null || !b.SubtypeName.StartsWith("OffroadSmallShortSuspension"));
                baseGrid.ConveyorLines = null;
                baseGrid.DisplayName = name;
                baseGrid.Name = null;
                baseGrid.IsStatic = false;
                baseGrid.LinearVelocity = Vector3.Zero;
                baseGrid.AngularVelocity = Vector3.Zero;
                for (int z=0;z<=8;z++) baseGrid.CubeBlocks.Add(Armour(0,7,z));
                var origin = pose.Translation + pose.Up * (1.9 - 3.5) + pose.Forward * 2;
                baseGrid.PositionAndOrientation = new MyPositionAndOrientation(origin, pose.Forward, pose.Up);
                builders.Add(baseGrid);
                for (int i=0;i<6;i++)
                {
                    var wheel = (MyObjectBuilder_CubeGrid)source[i+2].Clone();
                    var sign = i%2 == 0 ? -1 : 1;
                    double z = i < 2 ? 0 : (i == 2 || i == 4) ? 2 : 4;
                    var point = origin + pose.Right * (sign * 1.165) + pose.Up * 3.18 - pose.Forward * z;
                    wheel.PositionAndOrientation = new MyPositionAndOrientation(point, -pose.Up, pose.Right * sign);
                    wheel.Name = null;
                    wheel.DisplayName = "wheel" + i;
                    wheel.LinearVelocity = Vector3.Zero;
                    wheel.AngularVelocity = Vector3.Zero;
                    builders.Add(wheel);
                }
                MyAPIGateway.Entities.RemapObjectBuilderCollection(builders);
                foreach (var builder in builders)
                {
                    var grid = (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(builder);
                    if (builder == baseGrid) _targets.Add(grid);
                    else if (grid.DisplayName == "wheel0") _wheels.Add(grid);
                }
            }
        }
    }
}
